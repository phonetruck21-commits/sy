using System.Windows;

namespace SY.Optimizer.App.Views;

public partial class PreviewWindow : Window
{
    public PreviewWindow(string payload)
    {
        InitializeComponent();
        Payload.Text = payload;
    }

    void OnSend(object sender, RoutedEventArgs e) => DialogResult = true;

    /// <summary>Shows exactly what will be sent to the external AI provider. Returns true only if the user presses Send.</summary>
    public static bool Confirm(string payload) => new PreviewWindow(payload) { Owner = Application.Current.MainWindow }.ShowDialog() == true;
}
