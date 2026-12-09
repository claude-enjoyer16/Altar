using System.Windows;

namespace Altar.Pages;

public partial class NameDialog : Window
{
    private readonly HashSet<string> _taken;

    private NameDialog(string heading, string name, IEnumerable<string> taken)
    {
        InitializeComponent();
        Heading.Text = heading;
        NameBox.Text = name;
        _taken = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    public static string? Ask(Window? owner, string heading, string name, IEnumerable<string> taken)
    {
        var d = new NameDialog(heading, name, taken) { Owner = owner };
        return d.ShowDialog() == true ? d.NameBox.Text.Trim() : null;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        string? error = name.Length == 0 ? "Name is required."
            : _taken.Contains(name) ? "Another launcher already has that name." : null;
        if (error == null) { DialogResult = true; return; }
        Error.Text = error;
        Error.Visibility = Visibility.Visible;
    }
}
