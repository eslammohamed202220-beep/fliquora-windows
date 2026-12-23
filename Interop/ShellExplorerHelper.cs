using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Fliquora.Desktop.Interop;

public static class ShellExplorerHelper
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

    /// <summary>Preview only the active shell selection. The OLE drop payload is authoritative.</summary>
    public static List<string> GetSelectedExplorerFiles()
    {
        var files = new List<string>();
        object? shell = null, windows = null;
        try
        {
            IntPtr foreground = GetForegroundWindow();
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            if (shell == null) return files;
            windows = ((dynamic)shell).Windows();
            for (int i = 0; i < (int)((dynamic)windows).Count; i++)
            {
                object? window = null;
                try
                {
                    window = ((dynamic)windows).Item(i);
                    if (window != null && (long)((dynamic)window).HWND == foreground.ToInt64())
                    { Extract(window, files); return files; }
                }
                catch { }
                finally { Release(window); }
            }
            var name = new StringBuilder(256); GetClassName(foreground, name, name.Capacity);
            if (name.ToString() is "Progman" or "WorkerW")
            {
                object? desktop = null;
                try { int handle = 0; desktop = ((dynamic)windows).FindWindowSW(0, 0, 8, ref handle, 1); if (desktop != null) Extract(desktop, files); }
                finally { Release(desktop); }
            }
        }
        catch { }
        finally { Release(windows); Release(shell); }
        return files;
    }
    private static void Extract(object window, List<string> files)
    {
        object? document = null, selection = null;
        try
        {
            document = ((dynamic)window).Document;
            if (document == null) return;
            selection = ((dynamic)document).SelectedItems();
            if (selection == null) return;
            for (int i = 0; i < (int)((dynamic)selection).Count; i++)
            {
                object? item = null;
                try
                {
                    item = ((dynamic)selection).Item(i);
                    string path = (string)((dynamic)item!).Path;
                    if (File.Exists(path) || Directory.Exists(path)) files.Add(path);
                }
                catch { }
                finally { Release(item); }
            }
        }
        finally { Release(selection); Release(document); }
    }
    private static void Release(object? value)
    { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
}

