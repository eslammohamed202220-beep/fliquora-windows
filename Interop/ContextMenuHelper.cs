using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Fliquora.Desktop.Interop;

public static class ContextMenuHelper
{
    private const string MenuName = "Convert with Fliquora";
    private const string ShellKeyPath = @"Software\Classes\*\shell\Fliquora";

    public static bool IsContextMenuInstalled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ShellKeyPath);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    public static void InstallContextMenu()
    {
        try
        {
            string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;

            using (var key = Registry.CurrentUser.CreateSubKey(ShellKeyPath))
            {
                if (key != null)
                {
                    key.SetValue("", MenuName);
                    key.SetValue("Icon", $"\"{exePath}\",0");
                    key.SetValue("MultiSelectModel", "Player");

                    using var commandKey = key.CreateSubKey("command");
                    commandKey?.SetValue("", $"\"{exePath}\" \"%1\"");
                }
            }
        }
        catch { }
    }

    public static void UninstallContextMenu()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(ShellKeyPath, false);
        }
        catch { }
    }
}

