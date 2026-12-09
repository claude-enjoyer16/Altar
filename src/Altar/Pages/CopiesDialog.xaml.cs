using System.Windows;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class CopiesDialog : Window
{
    private sealed record Choice(string Label, Guid? Id)
    {
        public override string ToString() => Label;
    }

    private CopiesDialog(Launcher launcher)
    {
        InitializeComponent();
        Heading.Text = $"Profile copies for {launcher.Name}";
        var choices = new[] { new Choice("Off: pick a profile per slot", null) }
            .Concat(App.Instance.Data.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(p => new Choice("Copy from " + p.Name, p.Id)))
            .ToList();
        SourceBox.ItemsSource = choices;
        SourceBox.SelectedItem = choices.FirstOrDefault(c => c.Id == launcher.CopyFromProfileId);
    }

    public static bool Ask(Window? owner, Launcher launcher, out Guid? source)
    {
        var d = new CopiesDialog(launcher) { Owner = owner };
        var ok = d.ShowDialog() == true;
        source = (d.SourceBox.SelectedItem as Choice)?.Id;
        return ok;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (SourceBox.SelectedItem != null) { DialogResult = true; return; }
        Error.Text = "Pick a profile, or Off.";
        Error.Visibility = Visibility.Visible;
    }
}
