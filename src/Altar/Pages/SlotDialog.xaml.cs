using System.Windows;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class SlotDialog : Window
{
    private sealed record Choice(string Label, Guid? Id)
    {
        public override string ToString() => Label;
    }

    private static AltarData Data => App.Instance.Data;
    private readonly Launcher _launcher;
    private readonly LauncherEntry? _entry;

    private readonly bool _copy;
    private string? _madeCopy;
    private double? _scale;

    private SlotDialog(Launcher launcher, LauncherEntry? entry)
    {
        InitializeComponent();
        _launcher = launcher;
        _entry = entry;
        Heading.Text = launcher.IsHotbar ? (entry == null ? "Add to hotbar" : "Edit hotbar button")
            : entry == null ? $"Add slot to {launcher.Name}" : $"Edit slot in {launcher.Name}";

        var accounts = Data.Accounts
            .Where(a => a.Id == entry?.AccountId || launcher.IsHotbar || !launcher.ContainsAccount(a.Id))
            .Select(a => new Choice(a.DisplayName, a.Id)).ToList();
        var profiles = Data.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new Choice(p.Name, p.Id)).ToList();
        var proxies = new[] { new Choice("No proxy", null) }
            .Concat(Data.Proxies.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => new Choice(p.Name, p.Id)))
            .ToList();

        var presets = new[] { new Choice(entry?.Placement is { } pl ? $"Keep as is ({pl.Width}×{pl.Height})" : "RuneLite's default", null) }
            .Concat(Data.Presets.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => new Choice($"{p.Name}: {p.Summary}", p.Id)))
            .ToList();
        PresetBox.ItemsSource = presets;
        PresetBox.SelectedIndex = 0;

        AccountBox.ItemsSource = accounts;
        ProfileBox.ItemsSource = profiles;
        ProxyBox.ItemsSource = proxies;

        if (entry == null)
        {
            AccountBox.SelectedIndex = accounts.Count > 0 ? 0 : -1;
            ProfileBox.SelectedIndex = profiles.Count > 0 ? 0 : -1;
            ProxyBox.SelectedIndex = 0;
        }
        else
        {
            AccountBox.SelectedItem = accounts.FirstOrDefault(c => c.Id == entry.AccountId);
            ProfileBox.SelectedItem = profiles.FirstOrDefault(c => c.Id == entry.ProfileId);
            ProxyBox.SelectedItem = proxies.FirstOrDefault(c => c.Id == entry.ProxyId);
            ScaleBox.Text = entry.Scale?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }

        _copy = entry?.HasOwnCopy ?? launcher.CopyFromProfileId is not null;
        if (_copy)
        {
            ProfileBox.Visibility = Visibility.Collapsed;
            CopyInfo.Visibility = Visibility.Visible;
            var source = Data.CopySourceOf(launcher);
            CopyInfo.Text = entry != null ? $"{entry.ProfileCopy} (own copy)"
                : source != null ? $"Own copy of {source.Name}"
                : "Source profile deleted: pick another under ⋯ → Profile copies";
            if (entry == null && source == null) CopyInfo.Foreground = (System.Windows.Media.Brush)FindResource("Danger");
        }

        Hint.Text = accounts.Count == 0 ? "Every account is already in this launcher (or there are none yet)."
            : profiles.Count == 0 && !_copy ? "Add a profile on the Profiles screen first."
            : "";
        Hint.Visibility = Hint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public static LauncherEntry? Add(Window? owner, Launcher launcher)
    {
        var d = new SlotDialog(launcher, null) { Owner = owner };
        if (d.ShowDialog() != true) return null;
        if (d._copy)
        {
            var copied = launcher.AddEntry(d.Pick(d.AccountBox)!.Value, launcher.CopyFromProfileId!.Value, d.Pick(d.ProxyBox));
            copied.ProfileCopy = d._madeCopy;
            copied.Scale = d._scale;
            d.ApplyPreset(copied);
            return copied;
        }
        var added = launcher.AddEntry(d.Pick(d.AccountBox)!.Value, d.Pick(d.ProfileBox)!.Value, d.Pick(d.ProxyBox));
        added.Scale = d._scale;
        d.ApplyPreset(added);
        return added;
    }

    public static bool Edit(Window? owner, Launcher launcher, LauncherEntry entry)
    {
        var d = new SlotDialog(launcher, entry) { Owner = owner };
        if (d.ShowDialog() != true) return false;
        launcher.AssignAccount(entry, d.Pick(d.AccountBox)!.Value);
        if (!d._copy) entry.ProfileId = d.Pick(d.ProfileBox)!.Value;
        entry.ProxyId = d.Pick(d.ProxyBox);
        entry.Scale = d._scale;
        d.ApplyPreset(entry);
        return true;
    }

    private WindowPreset? PickedPreset => Pick(PresetBox) is { } id ? Data.Presets.FirstOrDefault(p => p.Id == id) : null;

    private void ApplyPreset(LauncherEntry entry)
    {
        if (PickedPreset is not { } preset) return;
        entry.Placement = Altar.Core.Tracking.WindowControl.OnScreen(
            preset.PlaceFrom(entry.Placement, Altar.Core.Tracking.WindowControl.PrimaryWorkArea()),
            Altar.Core.Tracking.WindowControl.MonitorWorkAreas());
        Altar.Core.Launching.AltarLog.Info($"Slot for '{Data.AccountOf(entry)?.DisplayName}' set to {preset}");
    }

    private Guid? Pick(System.Windows.Controls.ComboBox box) => (box.SelectedItem as Choice)?.Id;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string? error =
            AccountBox.SelectedItem == null ? "Pick an account." :
            !_copy && ProfileBox.SelectedItem == null ? "Pick a profile." :
            ProxyBox.SelectedItem == null ? "Pick a proxy (or No proxy)." :
            !LauncherEntry.TryParseScale(ScaleBox.Text, out _scale)
                ? $"Scale must be a number from {LauncherEntry.MinScale} to {LauncherEntry.MaxScale} (or blank for RuneLite's default)." : null;
        if (error == null && !_launcher.IsHotbar && _launcher.ContainsAccount(Pick(AccountBox)!.Value) && Pick(AccountBox) != _entry?.AccountId)
            error = "That account is already in this launcher.";
        if (error == null && _copy && _entry == null)
        {
            try { _madeCopy = ProfileCopies.Create(_launcher, ((Choice)AccountBox.SelectedItem!).Label); }
            catch (Exception ex) { error = "Couldn't make the profile copy: " + ex.Message; }
        }
        if (error == null) { DialogResult = true; return; }
        Error.Text = error;
        Error.Visibility = Visibility.Visible;
    }
}
