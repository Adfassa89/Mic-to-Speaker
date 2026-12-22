using System.Windows;

namespace MemeBoard.App;

public partial class RenameWindow
{
    private RenameWindow(string name)
    {
        InitializeComponent();
        NameBox.Text = name;
        NameBox.SelectAll();
        NameBox.Focus();
    }

    /// <summary>Returns the new name, or null if the user cancelled or left it empty.</summary>
    public static string? Ask(Window owner, string name)
    {
        var w = new RenameWindow(name) { Owner = owner };
        return w.ShowDialog() == true && w.NameBox.Text.Trim() is { Length: > 0 } text ? text : null;
    }

    private void OnRename(object sender, RoutedEventArgs e) => DialogResult = true;
}
