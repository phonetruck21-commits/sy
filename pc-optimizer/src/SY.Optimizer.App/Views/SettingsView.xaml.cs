using System.Windows;
using System.Windows.Controls;
using SY.Optimizer.App.ViewModels;

namespace SY.Optimizer.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    // PasswordBox cannot be data-bound by design; the key is encrypted (DPAPI) immediately and never shown again.
    void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm && sender is PasswordBox pb && pb.Password.Length > 0) vm.SetApiKey(pb.Password);
    }
}
