using System.Windows;
using SY.Optimizer.App.ViewModels;

namespace SY.Optimizer.App;

public partial class MainWindow : Window
{
    public MainViewModel Vm { get; }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = Vm = new MainViewModel();
    }
}
