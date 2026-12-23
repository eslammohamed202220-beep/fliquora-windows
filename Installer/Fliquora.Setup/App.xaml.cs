using System.Windows;
using System.Security.Principal;
using System.Reflection;
using System.IO;
namespace Fliquora.Setup;
public partial class App : Application
{
    private Mutex? _instance;
    protected override async void OnStartup(StartupEventArgs e)
    {
        _instance = new Mutex(false, "Local\\Fliquora.Setup." + WindowsIdentity.GetCurrent().User!.Value, out bool first);
        if (!first) { MessageBox.Show("Fliquora Setup is already open.", "Fliquora Setup"); Shutdown(); return; }
        base.OnStartup(e);
        if (e.Args.Contains("--install-silent"))
        {
            try
            {
                if (!e.Args.Contains("--accept-license")) throw new InvalidOperationException("Silent installation requires --accept-license. Read the Fliquora license before accepting. Run Setup without --install-silent to view the terms.");
                using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fliquora.Payload.zip") ?? throw new IOException("Embedded package is missing.");
                await InstallService.InstallAsync(payload, !e.Args.Contains("--no-desktop"),
                    InstallService.PreferenceEnabled("ContextMenuEnabled", true), InstallService.PreferenceEnabled("StartWithWindows", false), new Progress<double>());
                try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora", "setup-error.txt")); } catch { }
                Shutdown(0);
            }
            catch (Exception ex)
            {
                try
                {
                    string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora");
                    Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "setup-error.txt"), ex.ToString());
                }
                catch { }
                Shutdown(1);
            }
            return;
        }
        var window = new SetupWindow(); window.Closed += (_, _) => Shutdown(); window.Show();
    }
    protected override void OnExit(ExitEventArgs e) { _instance?.Dispose(); base.OnExit(e); }
}
