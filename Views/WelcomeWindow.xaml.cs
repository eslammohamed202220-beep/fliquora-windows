using System.Windows;
using Fliquora.Core.Models;

namespace Fliquora.Desktop.Views;
public partial class WelcomeWindow : Window
{
    public bool ChooseFiles { get; private set; }
    public bool Completed { get; private set; }
    public bool StartTourRequested { get; private set; }
    public bool AutoPlay { get; private set; }
    public IReadOnlyList<string> PracticeFiles { get; } = Array.Empty<string>();
    public WelcomeWindow(AppSettings settings)
    {
        InitializeComponent(); UI.WindowFinish.Attach(this);
        ShortcutStep.Text = settings.ModifierKeyConversion == "Disabled" ? "2   Open the wheel beside the sample" : "2   Tap " + settings.ModifierKeyConversion + " to open the wheel";
    }
    private void Watch_Click(object sender, RoutedEventArgs e) { AutoPlay = StartTourRequested = Completed = true; DialogResult = true; }
    private void Practice_Click(object sender, RoutedEventArgs e) { StartTourRequested = Completed = true; DialogResult = true; }
    private void Later_Click(object sender, RoutedEventArgs e) { Completed = true; Close(); }
    private void Choose_Click(object sender, RoutedEventArgs e) { ChooseFiles = Completed = true; DialogResult = true; }
}
