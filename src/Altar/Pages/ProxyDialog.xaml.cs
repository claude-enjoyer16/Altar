using System.IO;
using System.Windows;
using Altar.Core.Model;
using Microsoft.Win32;

namespace Altar.Pages;

public partial class ProxyDialog : Window
{
    private readonly Proxy _proxy;

    private ProxyDialog(Proxy proxy, bool isNew)
    {
        InitializeComponent();
        _proxy = proxy;
        Heading.Text = isNew ? "Add Proxy" : "Edit Proxy";
        NameBox.Text = proxy.Name;
        PortBox.Text = proxy.Port > 0 ? proxy.Port.ToString() : "";
        StartFileBox.Text = proxy.StartFilePath;
        Loaded += (_, _) => NameBox.Focus();
    }

    public static bool Show(Window? owner, Proxy proxy, bool isNew) =>
        new ProxyDialog(proxy, isNew) { Owner = owner }.ShowDialog() == true;

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Relay start file",
            Filter = "Scripts and programs (*.bat;*.cmd;*.vbs;*.ps1;*.exe)|*.bat;*.cmd;*.vbs;*.ps1;*.exe|All files (*.*)|*.*",
        };
        if (File.Exists(StartFileBox.Text)) dlg.InitialDirectory = Path.GetDirectoryName(StartFileBox.Text);
        if (dlg.ShowDialog(this) == true) StartFileBox.Text = dlg.FileName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var startFile = StartFileBox.Text.Trim().Trim('"');
        string? error = null;
        if (name.Length == 0) error = "Name is required.";
        else if (!int.TryParse(PortBox.Text.Trim(), out var port) || port is < 1 or > 65535) error = "Port must be a number from 1 to 65535.";
        else if (startFile.Length == 0) error = "Start file is required.";
        else if (!File.Exists(startFile)) error = "That start file doesn't exist.";
        else
        {
            _proxy.Name = name;
            _proxy.Port = port;
            _proxy.StartFilePath = startFile;
            DialogResult = true;
            return;
        }

        Error.Text = error;
        Error.Visibility = Visibility.Visible;
    }
}
