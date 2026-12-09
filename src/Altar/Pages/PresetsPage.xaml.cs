using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class PresetsPage : UserControl
{
    private static AltarData Data => App.Instance.Data;

    public PresetsPage()
    {
        InitializeComponent();
        Refresh();
    }

    private WindowPreset? Selected => List.SelectedItem as WindowPreset;

    private void Refresh(WindowPreset? select = null)
    {
        List.ItemsSource = null;
        List.ItemsSource = Data.Presets.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        List.SelectedItem = select;
        EmptyText.Visibility = Data.Presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EditButton.IsEnabled = DeleteButton.IsEnabled = Selected != null;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        EditButton.IsEnabled = DeleteButton.IsEnabled = Selected != null;

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Selected != null) Edit_Click(sender, e);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var preset = new WindowPreset();
        if (!PresetDialog.Show(Window.GetWindow(this), preset, isNew: true)) return;
        Data.Presets.Add(preset);
        App.Instance.Save();
        Altar.Core.Launching.AltarLog.Info($"Added {preset}");
        Refresh(preset);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } preset) return;
        if (!PresetDialog.Show(Window.GetWindow(this), preset, isNew: false)) return;
        App.Instance.Save();
        Refresh(preset);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } preset) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Delete preset {preset.Name}? Slots that used it keep their window where it is.",
                "Delete preset", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        Data.Presets.Remove(preset);
        App.Instance.Save();
        Refresh();
    }
}
