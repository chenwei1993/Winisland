using System.Windows;
using System.Windows.Controls;

namespace WinIsland.Panes;

public partial class LauncherView : UserControl
{
    public LauncherView() => InitializeComponent();

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag } && int.TryParse(tag, out var index))
        {
            (Window.GetWindow(this) as MainWindow)?.NavigateToPane(index);
        }
    }
}