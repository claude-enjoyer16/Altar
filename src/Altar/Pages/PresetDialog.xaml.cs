using System.Windows;
using System.Windows.Controls;
using Altar.Core.Model;
using Altar.Core.Tracking;

namespace Altar.Pages;

public partial class PresetDialog : Window
{
    private sealed record Source(string Label, IntPtr Window)
    {
        public override string ToString() => Label;
    }

    private readonly WindowPreset _preset;

    private PresetDialog(WindowPreset preset, bool isNew)
    {
        InitializeComponent();
        _preset = preset;
        Heading.Text = isNew ? "Add window preset" : "Edit window preset";
        NameBox.Text = preset.Name;
        WidthBox.Text = preset.Width.ToString();
        HeightBox.Text = preset.Height.ToString();
        PositionBox.IsChecked = preset.HasPosition;
        XBox.Text = preset.X?.ToString() ?? "";
        YBox.Text = preset.Y?.ToString() ?? "";
        Position_Changed(this, new RoutedEventArgs());

        var sessions = App.Instance.Sessions;
        var sources = sessions.All.Where(s => !s.Exited && s.Client != null)
            .Select(s => new Source($"{s.AccountName} ({LauncherName(s.LauncherId)})", s.Client!.Window)).ToList();
        var tracked = sessions.All.Where(s => !s.Exited && s.Client != null).Select(s => s.Client!.ClientPid).ToHashSet();
        try
        {
            sources.AddRange(OtherClients.Find(Win32SystemView.Instance, tracked)
                .Select(c => new Source($"{c.Name ?? "RuneLite (not logged in)"} (other RuneLite)", c.Window)));
        }
        catch {  }
        CopyBox.ItemsSource = sources;
        CopyBox.IsEnabled = sources.Count > 0;
        CopyBox.ToolTip = sources.Count > 0 ? "Take a running client's current size and position" : "No RuneLite is running";

        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    private static string LauncherName(Guid id) =>
        App.Instance.Data.Launchers.FirstOrDefault(l => l.Id == id) is { } l ? (l.IsHotbar ? "hotbar" : l.Name) : "launcher";

    public static bool Show(Window? owner, WindowPreset preset, bool isNew)
    {
        var d = new PresetDialog(preset, isNew) { Owner = owner };
        return d.ShowDialog() == true;
    }

    private void Copy_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (CopyBox.SelectedItem is not Source src) return;
        if (WindowControl.GetPlacement(src.Window) is not { } p)
        {
            ShowError("That window is gone.");
            return;
        }
        WidthBox.Text = p.Width.ToString();
        HeightBox.Text = p.Height.ToString();
        XBox.Text = p.X.ToString();
        YBox.Text = p.Y.ToString();
        PositionBox.IsChecked = true;
        Error.Visibility = Visibility.Collapsed;
    }

    private void PositionLabel_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        PositionBox.IsChecked = PositionBox.IsChecked != true;

    private void Position_Changed(object sender, RoutedEventArgs e) =>
        PositionRow.IsEnabled = PositionBox.IsChecked == true;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var withPos = PositionBox.IsChecked == true;
        int w = 0, h = 0, x = 0, y = 0;
        string? error =
            name.Length == 0 ? "Name is required." :
            App.Instance.Data.Presets.Any(p => p != _preset && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? "Another preset has that name." :
            !int.TryParse(WidthBox.Text.Trim(), out w) || !int.TryParse(HeightBox.Text.Trim(), out h) ||
            w < WindowPreset.MinSize || h < WindowPreset.MinSize || w > WindowPreset.MaxSize || h > WindowPreset.MaxSize
                ? $"Width and height must be whole numbers from {WindowPreset.MinSize} to {WindowPreset.MaxSize}." :
            withPos && (!int.TryParse(XBox.Text.Trim(), out x) || !int.TryParse(YBox.Text.Trim(), out y))
                ? "X and Y must be whole numbers (they can be negative on a monitor left of or above the main one)." : null;
        if (error != null) { ShowError(error); return; }

        _preset.Name = name;
        _preset.Width = w;
        _preset.Height = h;
        _preset.X = withPos ? x : null;
        _preset.Y = withPos ? y : null;
        DialogResult = true;
    }

    private void ShowError(string text)
    {
        Error.Text = text;
        Error.Visibility = Visibility.Visible;
    }
}
