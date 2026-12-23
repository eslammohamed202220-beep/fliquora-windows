using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Fliquora.Core.Services;

namespace Fliquora.Desktop.Tray;

public class TrayIconManager : IDisposable
{
    private const int WM_USER = 0x0400;
    private const int WM_TRAYICON = WM_USER + 101;

    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;

    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;

    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;

    private readonly SettingsService _settingsService;
    private HwndSource? _hwndSource;
    private IntPtr _hIcon = IntPtr.Zero;
    private bool _isCreated = false;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");

    public event Action? ShowWheelRequested;
    public event Action? ToggleFloatShelfRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenActivityRequested;
    public event Action? OpenGuideRequested;
    public event Action? OpenWorkflowsRequested;
    public event Action? ExitRequested;

    public TrayIconManager(SettingsService settingsService)
    {
        _settingsService = settingsService;
        InitTray();
    }

    private void InitTray()
    {
        try
        {
            var parameters = new HwndSourceParameters("FliquoraTrayListener")
            {
                WindowStyle = 0,
                Width = 0,
                Height = 0
            };
            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(HwndProc);

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "app.ico");
            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            }

            if (File.Exists(iconPath))
            {
                _hIcon = LoadImage(IntPtr.Zero, iconPath, 1, 16, 16, 0x00000010);
            }
            if (_hIcon == IntPtr.Zero)
                throw new InvalidOperationException("The tray icon could not be loaded.");

            AddIcon();
        }
        catch (Exception ex) { App.LogCrash("TrayInitialization", ex); }
    }

    private IntPtr HwndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreated != 0 && (uint)msg == _taskbarCreated)
        {
            _isCreated = false;
            try { AddIcon(); } catch (Exception ex) { App.LogCrash("TrayRecovery", ex); }
        }
        if (msg == WM_TRAYICON)
        {
            int mouseMsg = lParam.ToInt32();
            if (mouseMsg == WM_LBUTTONDBLCLK)
            {
                ShowWheelRequested?.Invoke();
                handled = true;
            }
            else if (mouseMsg == WM_RBUTTONUP)
            {
                ShowContextMenu();
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private void AddIcon()
    {
        if (_hwndSource == null || _hIcon == IntPtr.Zero) return;
        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _hwndSource.Handle, uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP, uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon, szTip = "Fliquora — files, with less friction"
        };
        if (!Shell_NotifyIcon(NIM_ADD, ref data)) throw new InvalidOperationException("Windows could not create the notification-area icon.");
        _isCreated = true;
    }

    private void ShowContextMenu()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var menu = new ContextMenu();
            var workflows = new MenuItem { Header = "Saved actions & automatic folders" };
            workflows.Click += (_, _) => OpenWorkflowsRequested?.Invoke(); menu.Items.Add(workflows);

            var itemWheel = new MenuItem { Header = "Open Fliquora" };
            itemWheel.Click += (s, e) => ShowWheelRequested?.Invoke();

            var itemShelf = new MenuItem { Header = "File shelf" };
            itemShelf.Click += (s, e) => ToggleFloatShelfRequested?.Invoke();

            var itemSettings = new MenuItem { Header = "Preferences…" };
            itemSettings.Click += (s, e) => OpenSettingsRequested?.Invoke();
            var itemActivity = new MenuItem { Header = "Activity" };
            itemActivity.Click += (_, _) => OpenActivityRequested?.Invoke();
            var itemGuide = new MenuItem { Header = "Quick guide" };
            itemGuide.Click += (_, _) => OpenGuideRequested?.Invoke();

            var itemStartup = new MenuItem
            {
                Header = "Launch when I sign in",
                IsCheckable = true,
                IsChecked = _settingsService.Settings.StartWithWindows
            };
            itemStartup.Click += (s, e) =>
            {
                _settingsService.Settings.StartWithWindows = itemStartup.IsChecked;
                _settingsService.Save();
            };

            var itemSound = new MenuItem
            {
                Header = "Sound feedback",
                IsCheckable = true,
                IsChecked = _settingsService.Settings.SoundFeedback
            };
            itemSound.Click += (s, e) =>
            {
                _settingsService.Settings.SoundFeedback = itemSound.IsChecked;
                SoundService.SoundEnabled = itemSound.IsChecked;
                _settingsService.Save();
            };

            var itemExit = new MenuItem { Header = "Quit Fliquora" };
            itemExit.Click += (s, e) => ExitRequested?.Invoke();

            menu.Items.Add(itemWheel);
            menu.Items.Add(itemShelf);
            menu.Items.Add(itemActivity);
            menu.Items.Add(new Separator());
            menu.Items.Add(itemSettings);
            menu.Items.Add(itemStartup);
            menu.Items.Add(itemSound);
            menu.Items.Add(itemGuide);
            menu.Items.Add(new Separator());
            menu.Items.Add(itemExit);

            if (_hwndSource != null) SetForegroundWindow(_hwndSource.Handle);
            menu.IsOpen = true;
        });
    }

    public void Dispose()
    {
        if (_isCreated && _hwndSource != null)
        {
            var nid = new NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwndSource.Handle,
                uID = 1
            };
            Shell_NotifyIcon(NIM_DELETE, ref nid);
            _isCreated = false;
        }

        if (_hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }

        _hwndSource?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr LoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}

