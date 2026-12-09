using System.Windows;
using System.Windows.Controls;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class ProfilesPage : UserControl
{
    private static AltarData Data => App.Instance.Data;

    public ProfilesPage()
    {
        InitializeComponent();
        Refresh();
    }

    private Profile? Selected => List.SelectedItem as Profile;

    private void Refresh(Profile? select = null)
    {
        IReadOnlyList<string> names;
        try { names = RuneLiteProfiles.ReadNames(); }
        catch (Exception ex)
        {
            names = Array.Empty<string>();
            AltarLog.Error($"Reading RuneLite profiles failed: {ex.Message}");
        }

        var added = Data.Profiles.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        RuneLiteNames.ItemsSource = names.Where(n => !added.Contains(n)).ToList();
        RuneLiteNames.SelectedIndex = RuneLiteNames.Items.Count > 0 ? 0 : -1;
        AddButton.IsEnabled = RuneLiteNames.Items.Count > 0;

        Info.Text = names.Count == 0
            ? $"No RuneLite profiles found in {RuneLiteProfiles.DefaultPath}."
            : "";
        Info.Visibility = names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        List.ItemsSource = null;
        List.ItemsSource = Data.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        List.SelectedItem = select;
        DeleteButton.IsEnabled = Selected != null;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        DeleteButton.IsEnabled = Selected != null;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (RuneLiteNames.SelectedItem is not string name) return;
        var profile = new Profile { Name = name };
        Data.Profiles.Add(profile);
        App.Instance.Save();
        Refresh(profile);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile) return;

        var usedBy = Data.LaunchersUsingProfile(profile.Id);
        var message = usedBy.Count == 0
            ? $"Delete {profile.Name}? (Only removes it from Altar; the RuneLite profile itself is kept.)"
            : $"{profile.Name} is used in: {string.Join(", ", usedBy.Select(l => l.Name))}.\n\n" +
              "Deleting it blocks those slots (marked in red) until each is given another profile. " +
              "The rest of those launchers still launch.\n\nDelete anyway?";
        if (MessageBox.Show(Window.GetWindow(this), message, "Delete profile", MessageBoxButton.YesNo,
                usedBy.Count == 0 ? MessageBoxImage.Question : MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        Data.DeleteProfile(profile.Id);
        App.Instance.Save();
        AltarLog.Info($"Deleted profile '{profile.Name}' (used in {usedBy.Count} launcher(s))");
        Refresh();
    }
}
