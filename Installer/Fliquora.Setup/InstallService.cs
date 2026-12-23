using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.IO.Pipes;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Fliquora.Setup;

internal static class InstallService
{
    public static string InstallDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Fliquora");
    private static string PreferencesFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora", "settings.json");
    private const string ShellKey = @"Software\Classes\*\shell\Fliquora";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Fliquora";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ManifestName = "installed-files.json";

    public static JsonObject ReadPreferences()
    { try { return JsonNode.Parse(File.ReadAllText(PreferencesFile)) as JsonObject ?? new(); } catch { return new(); } }
    public static bool PreferenceEnabled(string name, bool fallback)
    { try { return ReadPreferences()[name]?.GetValue<bool>() ?? fallback; } catch { return fallback; } }

    private static void CheckInstallDirectory()
    {
        if (!Directory.Exists(InstallDirectory)) return;
        if ((File.GetAttributes(InstallDirectory) & FileAttributes.ReparsePoint) != 0 ||
            Directory.EnumerateFileSystemEntries(InstallDirectory, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
                .Any(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0))
            throw new IOException("The installation folder contains a link. Move that link out of the folder before updating.");
    }

    public static async Task InstallAsync(Stream payload, bool desktop, bool context, bool startup, IProgress<double> progress)
    {
        CheckInstallDirectory();
        string stage = InstallDirectory + ".update." + Guid.NewGuid().ToString("N");
        string backup = InstallDirectory + ".backup." + Guid.NewGuid().ToString("N");
        bool committed = false, oldMoved = false;
        try
        {
            var files = (await PackageFiles.ExtractAsync(payload, stage, progress)).ToList();
            if (!File.Exists(Path.Combine(stage, "Fliquora.Uninstall.exe"))) throw new IOException("The package is missing its uninstaller.");
            foreach(string tool in new[]{"ffmpeg.exe","ffprobe.exe"})
                if(!File.Exists(Path.Combine(stage,"tools",tool)))throw new IOException("The package is missing its audio/video backend. Download the complete Fliquora installer.");
            foreach (string dependency in new[] { "Assets/Ocr/ara.traineddata", "Assets/Ocr/eng.traineddata", "Assets/Ocr/pdf.ttf", "x64/tesseract50.dll", "x64/leptonica-1.82.0.dll", "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" })
                if (!File.Exists(Path.Combine(stage, dependency))) throw new IOException("The package is missing an OCR component. Download the complete Fliquora installer.");
            files.Add(ManifestName);
            File.WriteAllText(Path.Combine(stage, ManifestName), JsonSerializer.Serialize(files));
            await CloseAppAsync();
            if (Directory.Exists(InstallDirectory)) { await MoveDirectoryAsync(InstallDirectory, backup); oldMoved = true; }
            await MoveDirectoryAsync(stage, InstallDirectory); committed = true;
            RegisterWindows(desktop, context, startup);
            var preferences = ReadPreferences(); preferences["ContextMenuEnabled"] = context; preferences["StartWithWindows"] = startup;
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile)!);
            string temporary = PreferencesFile + ".setup.tmp";
            try { File.WriteAllText(temporary, preferences.ToJsonString()); File.Move(temporary, PreferencesFile, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        catch
        {
            if (committed) DeleteStaging(InstallDirectory, allowInstall: true);
            if (oldMoved && Directory.Exists(backup)) await MoveDirectoryAsync(backup, InstallDirectory);
            throw;
        }
        finally { if (Directory.Exists(stage)) DeleteStaging(stage); }
        if (oldMoved)
        {
            // Keep user-added files when migrating older script-based installations.
            var known = ReadManifest(backup) ?? ReadManifest(InstallDirectory)!;
            foreach (string path in Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(backup, path);
                if (known.Any(k => k.Replace('/', '\\').Equals(relative, StringComparison.OrdinalIgnoreCase))) continue;
                string target = PackageFiles.SafePath(InstallDirectory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!File.Exists(target)) File.Move(path, target);
            }
            try { DeleteStaging(backup); } catch { /* A locked old file may remain in the version backup. */ }
        }
    }

    private static async Task MoveDirectoryAsync(string source, string destination)
    {
        // Explorer and scanners can retain directory/image handles just after process exit.
        for (int attempt = 0; ; attempt++)
        {
            try { Directory.Move(source, destination); return; }
            catch (Exception ex) when (attempt < 30 &&
                (ex is UnauthorizedAccessException || ex is IOException io && (io.HResult & 0xffff) is 5 or 32 or 33))
            { await Task.Delay(100); }
        }
    }

    private static async Task CloseAppAsync(string name = "Fliquora")
    {
        string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name, name + ".exe");
        var running = Process.GetProcessesByName(name).Where(p =>
        { try { return string.Equals(p.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase); } catch { return false; } }).ToArray();
        if (running.Length == 0) return;
        try
        {
            string? blocked = await ReadUpdateBlockReasonAsync();
            if (blocked != null) throw new IOException(blocked);
            using var request = Process.Start(new ProcessStartInfo(executable, "--shutdown-if-idle") { UseShellExecute = false, CreateNoWindow = true });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            foreach (var process in running) await process.WaitForExitAsync(timeout.Token);
            if (request != null) await request.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            bool guideOpen = running.Any(p => { try { p.Refresh(); return !p.HasExited && p.MainWindowTitle == "Welcome to Fliquora"; } catch (InvalidOperationException) { return false; } });
            throw new IOException(guideOpen
                ? "Close the Welcome to Fliquora guide using Later, then click Try again. The installed older version keeps the guide open during updates."
                : "Fliquora is still open. Save or cancel any editing/preferences windows, finish or cancel conversions in Activity, then quit Fliquora from its tray menu and try again.");
        }
        finally { foreach (var process in running) process.Dispose(); }
    }

    private static async Task<string?> ReadUpdateBlockReasonAsync()
    {
        // Older releases use a one-way pipe. Failure to query must retain the safe idle-shutdown fallback.
        try
        {
            string name = "Fliquora.Windows." + WindowsIdentity.GetCurrent().User!.Value;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(timeout.Token);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, leaveOpen: true);
            await writer.WriteLineAsync("[\"--update-status\"]".AsMemory(), timeout.Token);
            string? response = await reader.ReadLineAsync(timeout.Token);
            return response is { Length: < 4096 } ? JsonSerializer.Deserialize<string>(response) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or JsonException)
        { return null; }
    }

    private static void RegisterWindows(bool desktop, bool context, bool startup)
    {
        string exe = Path.Combine(InstallDirectory, "Fliquora.exe");
        string setup = Path.Combine(InstallDirectory, "Fliquora.Uninstall.exe");
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", "Fliquora"); key.SetValue("DisplayVersion", typeof(InstallService).Assembly.GetName().Version?.ToString(3) ?? "1.7.0");
            key.SetValue("InstallLocation", InstallDirectory); key.SetValue("DisplayIcon", exe);
            key.SetValue("UninstallString", $"\"{setup}\" --uninstall");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord); key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        if (context)
        {
            using var key = Registry.CurrentUser.CreateSubKey(ShellKey);
            key.SetValue("", "Convert with Fliquora"); key.SetValue("Icon", $"\"{exe}\",0"); key.SetValue("MultiSelectModel", "Player");
            using var command = key.CreateSubKey("command"); command.SetValue("", $"\"{exe}\" \"%1\"");
        }
        else Registry.CurrentUser.DeleteSubKeyTree(ShellKey, false);
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
        { if (startup) run.SetValue("Fliquora", $"\"{exe}\" --background"); else run.DeleteValue("Fliquora", false); }
        MakeShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs), exe, true);
        MakeShortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), exe, desktop);
    }
    private static void MakeShortcut(string directory, string exe, bool create)
    {
        if (directory.Length == 0 || !Directory.Exists(directory)) return;
        string path = Path.Combine(directory, "Fliquora.lnk");
        if (!create) { if (File.Exists(path)) File.Delete(path); return; }
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        object? shortcut = null;
        try
        {
            dynamic wsh = shell; shortcut = wsh.CreateShortcut(path); dynamic link = shortcut;
            link.TargetPath = exe; link.WorkingDirectory = InstallDirectory; link.Description = "Fliquora — offline file tools";
            link.IconLocation = exe + ",0"; link.Save();
        }
        finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); Marshal.FinalReleaseComObject(shell); }
    }
    private static IReadOnlyList<string>? ReadManifest(string directory)
    {
        string file = Path.Combine(directory, ManifestName);
        if (!File.Exists(file)) return null;
        if (new FileInfo(file).Length > 2 * 1024 * 1024) throw new IOException("The installed file list is invalid.");
        return JsonSerializer.Deserialize<string[]>(File.ReadAllText(file));
    }
    private static void DeleteStaging(string path, bool allowInstall = false)
    {
        string full = Path.GetFullPath(path);
        if (!(allowInstall && full.Equals(InstallDirectory, StringComparison.OrdinalIgnoreCase)) &&
            !full.StartsWith(InstallDirectory + ".update.", StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(InstallDirectory + ".backup.", StringComparison.OrdinalIgnoreCase)) throw new IOException("Unexpected setup directory.");
        Directory.Delete(full, true);
    }
    public static async Task UninstallAsync()
    {
        CheckInstallDirectory(); await CloseAppAsync();
        var files = ReadManifest(InstallDirectory) ?? throw new IOException("The installed file list is missing. Run setup again before uninstalling.");
        var paths = files.Select(f => PackageFiles.SafePath(InstallDirectory, f)).ToArray();
        foreach (string file in paths.Where(p => !Path.GetFileName(p).Equals("Fliquora.Uninstall.exe", StringComparison.OrdinalIgnoreCase)))
            if (File.Exists(file)) File.Delete(file);
        Registry.CurrentUser.DeleteSubKeyTree(ShellKey, false); Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue("Fliquora", false);
        MakeShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "", false);
        MakeShortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "", false);
        foreach (string dir in Directory.EnumerateDirectories(InstallDirectory, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        // The running setup executable is removed after this process exits. No recursive delete.
        string script = Path.Combine(Path.GetTempPath(), "Fliquora-cleanup-" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(script, """
            param([string]$InstallDir,[int]$WaitPid)
            $expected = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\Fliquora'))
            if ([IO.Path]::GetFullPath($InstallDir) -ne $expected) { exit 1 }
            $setupProcess = Get-Process -Id $WaitPid -ErrorAction SilentlyContinue
            if ($setupProcess) { $setupProcess.WaitForExit() }
            Remove-Item -LiteralPath (Join-Path $expected 'Fliquora.Uninstall.exe') -Force -ErrorAction SilentlyContinue
            if ((Test-Path -LiteralPath $expected) -and !(Get-ChildItem -LiteralPath $expected -Force | Select-Object -First 1)) { Remove-Item -LiteralPath $expected -Force }
            Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
            """);
        var cleanup = new ProcessStartInfo("powershell.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-InstallDir", InstallDirectory, "-WaitPid", Environment.ProcessId.ToString() }) cleanup.ArgumentList.Add(argument);
        Process.Start(cleanup);
    }
}

