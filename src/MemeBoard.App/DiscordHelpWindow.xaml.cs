using System.Windows;
using MemeBoard.Core;

namespace MemeBoard.App;

public partial class DiscordHelpWindow
{
    public DiscordHelpWindow(Route route, string? micName)
    {
        InitializeComponent();
        InputName.Text = Messages.DiscordInput(route, micName);
        if (route == Route.InMic) KeepOpen.Visibility = Visibility.Collapsed; // the voice no longer depends on MemeBoard
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
