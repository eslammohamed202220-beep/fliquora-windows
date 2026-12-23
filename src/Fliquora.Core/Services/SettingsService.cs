using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Fliquora.Core.Models;

namespace Fliquora.Core.Services;

public class SettingsService
{
    private readonly string SettingsDir;
    private readonly string SettingsFile;
    private string _lastSavedJson = "{}";
    private const string StartupRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "Fliquora";

    public AppSettings Settings { get; private set; } = new();

    public SettingsService(string? directory = null)
    {
        SettingsDir = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fliquora");
        SettingsFile = Path.Combine(SettingsDir, "settings.json");
        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                string json = File.ReadAllText(SettingsFile);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null) Settings = loaded;
            }
        }
        catch
        {
            Settings = new AppSettings();
        }
        _lastSavedJson = JsonSerializer.Serialize(Settings);
    }

    public string? LastError { get; private set; }

    public bool Save(bool updateStartup = true)
    {
        string temporary = SettingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(SettingsDir);
            string json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(temporary, json);
            File.Move(temporary, SettingsFile, true);
            _lastSavedJson = json;

            if (updateStartup) UpdateWindowsStartup(Settings.StartWithWindows);
            LastError = null;
            return true;
        }
        catch (Exception ex) { Settings = JsonSerializer.Deserialize<AppSettings>(_lastSavedJson) ?? new(); LastError = ex.Message; return false; }
        finally { try { File.Delete(temporary); } catch { } }
    }

    public static void UpdateWindowsStartup(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryKey, true);
            if (key == null) return;

            string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;

            if (enable)
            {
                key.SetValue(AppRegistryName, $"\"{exePath}\" --background");
            }
            else
            {
                if (key.GetValue(AppRegistryName) != null)
                {
                    key.DeleteValue(AppRegistryName, false);
                }
            }
        }
        catch { }
    }
}


