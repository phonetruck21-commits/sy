using System.Data;
using System.Windows.Controls;

namespace SY.Optimizer.App.Views;

public partial class ModulesView : UserControl
{
    public ModulesView() => InitializeComponent();

    void OnAutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.PropertyName.StartsWith('_')) { e.Cancel = true; return; }
        if (sender is DataGrid { ItemsSource: DataView view } && view.Table?.Columns[e.PropertyName] is { } col) e.Column.Header = col.Caption;
        e.Column.MaxWidth = 520;
    }
}
