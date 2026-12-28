using System.Windows;
using System.Windows.Controls;

namespace AxiomOptimizer;

public partial class DisplayView : UserControl
{
    public DisplayView()
    {
        InitializeComponent();
        Loaded += (_, _) => Arrange(Prefs.Now.Layout);
    }

    static void Place(UIElement item, int row, int column, int rows = 1, int columns = 1)
    {
        Grid.SetRow(item, row); Grid.SetColumn(item, column); Grid.SetRowSpan(item, rows); Grid.SetColumnSpan(item, columns);
    }

    void Arrange(string layout)
    {
        var side = layout != "Below";
        var controls = layout == "Right" ? 1 : 0;
        var star = new GridLength(1, GridUnitType.Star);
        for (var i = 0; i < 2; i++) Host.ColumnDefinitions[i].Width = side && i == controls ? new GridLength(320) : star;
        ColorList.Tag = side ? 1 : 2;
        if (side) { Place(AdjustPane, 0, controls, 2); Place(PreviewPane, 0, 1 - controls); Place(PresetPane, 1, 1 - controls); }
        else { Place(PreviewPane, 0, 0, 1, 2); Place(AdjustPane, 1, 0); Place(PresetPane, 1, 1); }
    }
}
