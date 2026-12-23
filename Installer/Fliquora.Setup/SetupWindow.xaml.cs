using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using Fliquora.Desktop.UI;

namespace Fliquora.Setup;
public partial class SetupWindow : Window
{
    private bool _busy, _done;
    private readonly bool _uninstall = Environment.GetCommandLineArgs().Contains("--uninstall");
    public SetupWindow()
    {
        ThemeService.Apply("System"); InitializeComponent(); WindowFinish.Attach(this);
        VersionLabel.Text = "FLIQUORA  /  " + Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        LocationText.Text = InstallService.InstallDirectory;
        StartupCheck.IsChecked = InstallService.PreferenceEnabled("StartWithWindows", false);
        ContextCheck.IsChecked = InstallService.PreferenceEnabled("ContextMenuEnabled", true);
        AgreementCheck.Checked += (_, _) => UpdateInstallAvailability();
        AgreementCheck.Unchecked += (_, _) => UpdateInstallAvailability();
        if (_uninstall)
        {
            Heading.Text = "Remove Fliquora?"; Description.Text = "Installed application files and Windows shortcuts will be removed. Your original files, generated results and preferences are kept.";
            OptionsPanel.Visibility = LicensePanel.Visibility = Visibility.Collapsed; InstallButton.Content = "Uninstall";
        }
        else if (Directory.Exists(InstallService.InstallDirectory)) InstallButton.Content = "Update Fliquora";
        UpdateInstallAvailability();
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
    }
    private void UpdateInstallAvailability() => InstallButton.IsEnabled = !_busy && (_done || _uninstall || AgreementCheck.IsChecked == true);

    private void ViewLicense_Click(object sender, RoutedEventArgs e)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fliquora.License.txt");
        if (stream == null) { MessageBox.Show(this, "The license is missing. Use a complete official installer.", "Fliquora Setup"); return; }
        using var reader = new StreamReader(stream);
        var text = new System.Windows.Controls.TextBox { Text = reader.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, Margin = new Thickness(20), BorderThickness = new Thickness(0), FontSize = 13 };
        text.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SurfaceBrush");
        text.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextBrush");
        var dialog = new Window { Title = "Fliquora — License", Owner = this, Width = 620, Height = 640, MinWidth = 420, MinHeight = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = text };
        dialog.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        WindowFinish.Attach(dialog); dialog.ShowDialog();
    }
    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            if (!_uninstall) Process.Start(new ProcessStartInfo(Path.Combine(InstallService.InstallDirectory, "Fliquora.exe"), "--guide") { UseShellExecute = true });
            Close(); return;
        }
        if (!_uninstall && AgreementCheck.IsChecked != true) return;
        _busy = true; InstallButton.IsEnabled = OptionsPanel.IsEnabled = false;
        LicensePanel.IsEnabled = false;
        Progress.Visibility = Visibility.Visible; StatusText.Text = "Preparing your installation…";
        bool desktop = DesktopCheck.IsChecked == true, context = ContextCheck.IsChecked == true, startup = StartupCheck.IsChecked == true;
        try
        {
            if (_uninstall) await Task.Run(InstallService.UninstallAsync);
            else
            {
                var progress = new Progress<double>(value => { Progress.Value = value * 100; StatusText.Text = "Installing Fliquora…"; });
                await Task.Run(async () =>
                {
                    using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fliquora.Payload.zip") ?? throw new InvalidOperationException("The embedded application package is missing. Build with Installer/Build-Release.ps1.");
                    await InstallService.InstallAsync(payload, desktop, context, startup, progress);
                });
            }
            _done = true; Progress.Value = 100;
            Heading.Text = _uninstall ? "All done." : "You're ready to flow.";
            StatusText.Text = _uninstall ? "Fliquora has been removed. Your files and preferences are preserved." : "Installed successfully. Open Fliquora to get started.";
            InstallButton.Content = _uninstall ? "Close" : "Open Fliquora";
        }
        catch (Exception ex) { StatusText.Text = ex.Message; InstallButton.Content = "Try again"; }
        finally { _busy = false; OptionsPanel.IsEnabled = LicensePanel.IsEnabled = !_done; UpdateInstallAvailability(); }
    }
}
