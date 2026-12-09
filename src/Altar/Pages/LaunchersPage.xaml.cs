using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class LaunchersPage : UserControl
{
    private static AltarData Data => App.Instance.Data;
    private static ClientSessions Sessions => App.Instance.Sessions;
    private static LauncherRuns Runs => App.Instance.Runs;

    private static Guid? _lastSelected;

    private bool _rendering;

    private static readonly Brush Green = Hex("#23A55A"), Yellow = Hex("#F0B232"), Red = Hex("#DA373C"),
        Grey = Hex("#80848E"), None = Brushes.Transparent;

    private static Brush Hex(string c) => (Brush)new BrushConverter().ConvertFromString(c)!;
    private static Brush Fg => (Brush)Application.Current.Resources["Fg"];
    private static Brush Muted => (Brush)Application.Current.Resources["FgMuted"];

    public LaunchersPage()
    {
        InitializeComponent();
        Sessions.Changed += Render;
        Runs.Changed += Render;
        App.Instance.RelaysChecked += Render;
        Unloaded += (_, _) =>
        {
            Sessions.Changed -= Render;
            Runs.Changed -= Render;
            App.Instance.RelaysChecked -= Render;
        };
        Render();
    }

    private Launcher? Selected =>
        _lastSelected is { } id ? Data.UserLaunchers.FirstOrDefault(l => l.Id == id) : null;

    private sealed record LauncherItem(Launcher Launcher, string Name, Brush Dot, string? Tip)
    {
        public bool Equals(LauncherItem? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public override string ToString() => Name;
    }

    internal sealed record SlotRow(LauncherEntry Entry, ClientSession? Session, string Number, string Account,
        Brush AccountBrush, string Details, string State, Brush StateBrush, Brush Dot,
        Visibility RelaunchVisibility, string RelaunchTip,
        Visibility CenterVisibility, Visibility XVisibility, bool CanX, string? XTip)
    {
        public bool Equals(SlotRow? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public override string ToString() => $"{Number}. {Account}";
    }

    private void Render()
    {
        _rendering = true;
        try
        {
            if (Selected == null) _lastSelected = Data.UserLaunchers.FirstOrDefault()?.Id;
            var items = Data.UserLaunchers.Select(l =>
            {
                var running = Sessions.RunningFor(l.Id).Count;
                var trouble = l.Entries.Count(e => Sessions.LatestFor(e) is { Hung: true, Exited: false } or { Crashed: true });
                var dot = Runs.IsLaunching(l) ? Yellow : trouble > 0 ? Red : running > 0 ? Green : None;
                var tip = Runs.IsLaunching(l) ? "Launching…"
                    : trouble > 0 ? $"{trouble} client(s) crashed or not responding"
                    : running > 0 ? $"{running} client(s) running" : null;
                return new LauncherItem(l, l.Name, dot, tip);
            }).ToList();
            LauncherList.ItemsSource = items;
            LauncherList.SelectedItem = items.FirstOrDefault(i => i.Launcher.Id == _lastSelected);

            var launcher = Selected;
            NoLauncher.Visibility = launcher == null ? Visibility.Visible : Visibility.Collapsed;
            Detail.Visibility = launcher == null ? Visibility.Collapsed : Visibility.Visible;
            if (launcher != null) RenderDetail(launcher);
        }
        finally { _rendering = false; }
    }

    private void RenderDetail(Launcher launcher)
    {
        LauncherName.Text = launcher.Name;
        var running = Sessions.RunningFor(launcher.Id).Count;
        var launching = Runs.IsLaunching(launcher);

        Summary.Text = $"{launcher.Entries.Count} slot(s) · {running} running" +
                       (launching ? " · launching…" : "") +
                       (launcher.HasGhosts ? " · has empty slots: fill them in or remove them to launch" : "") +
                       (launcher.CopyFromProfileId is null ? ""
                           : Data.CopySourceOf(launcher) is { } src ? $" · new slots get their own copy of {src.Name}"
                           : " · profile copies: source profile deleted");

        LaunchButton.Content = launching ? "Stop" : "Launch";
        LaunchButton.Style = (Style)Application.Current.Resources[launching ? "DangerButton" : "PrimaryButton"];
        LaunchButton.IsEnabled = launching || launcher.CanLaunch;
        LaunchButton.ToolTip = launching ? "Stop starting the remaining clients (started ones keep running)"
            : launcher.HasGhosts ? "Fill in or remove the empty slots first"
            : launcher.Entries.Count == 0 ? "Add a slot first"
            : $"Start every slot that isn't running, {Data.Settings.LaunchDelaySeconds} s apart";
        CloseAllButton.IsEnabled = running > 0 || launching;

        Slots.ItemsSource = launcher.Entries.Select((e, i) => Row(e, i + 1)).ToList();
    }

    internal static SlotRow Row(LauncherEntry e, int number)
    {
        var account = Data.AccountOf(e);
        var profile = Data.ProfileOf(e);
        var proxy = Data.ProxyOf(e);
        var details = (e.ProfileCopy is { } copy ? $"{copy} (own copy)" : profile?.Name ?? "(deleted profile)") + " · " +
                      (e.ProxyId is null ? "no proxy" : proxy?.Name ?? "(deleted proxy)") +
                      (e.Scale is { } sc ? $" · scale {sc.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "");

        var session = Sessions.LatestFor(e);
        var note = Runs.NoteFor(e);
        var problem = Data.EntryProblem(e);
        string state;
        Brush dot, stateBrush = Muted;

        if (session is { Exited: false, Hung: true, Closing: false } h)
        {
            state = $"Not responding ({h.UnresponsiveFor?.TotalSeconds ?? 0:0} s)";
            dot = Red;
            stateBrush = Red;
        }
        else if (session is { Exited: false } s)
        {
            state = s.State;
            dot = s.Client != null && !s.Closing ? Green : Yellow;
            stateBrush = Fg;
        }
        else if (problem != null)
        {
            state = problem;
            dot = Red;
            stateBrush = Red;
        }
        else if (note != null)
        {
            state = note;
            var bad = note.StartsWith("Blocked") || note.StartsWith("Failed");
            dot = bad ? Red : note.StartsWith("Not started") ? None : Yellow;
            if (bad) stateBrush = Red;
        }
        else if (session is { Exited: true } x)
        {
            state = x.State;
            dot = x.Crashed ? Red : Grey;
            if (x.Crashed) stateBrush = Red;
        }
        else
        {
            var relay = proxy != null && App.Instance.RelayStatuses.TryGetValue(proxy.Id, out var r) ? r : null;
            state = relay is { Ok: false } ? $"Relay {proxy!.Name} down: will be blocked" : "Not running";
            dot = None;
            if (relay is { Ok: false }) stateBrush = Red;
        }

        var live = session is { Exited: false };
        var canClose = live && session!.Client != null && !session.Closing;
        var canRelaunch = problem == null && !Runs.IsRelaunching(e) && Runs.NoteFor(e) is null or "Not started (stopped)"
                          && (session is { Exited: true } || session is { Exited: false, Hung: true, Closing: false });
        return new SlotRow(e, session, number.ToString(),
            account?.DisplayName ?? "(empty slot)", account == null ? Red : Fg,
            details, state, stateBrush, dot,
            RelaunchVisibility: canRelaunch ? Visibility.Visible : Visibility.Collapsed,
            RelaunchTip: live ? "Kill this frozen client and start it again" : "Start this slot again, same account, profile, proxy and position",
            CenterVisibility: canClose ? Visibility.Visible : Visibility.Collapsed,
            XVisibility: live || session is { Exited: true } ? Visibility.Visible : Visibility.Collapsed,
            CanX: canClose || session is { Exited: true },
            XTip: live ? (canClose ? "Close this client" : "Can close once its window is found") : "Clear");
    }

    private void LauncherList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rendering || LauncherList.SelectedItem is not LauncherItem item) return;
        _lastSelected = item.Launcher.Id;
        Render();
    }

    private void NewLauncher_Click(object sender, RoutedEventArgs e)
    {
        var name = NameDialog.Ask(Window.GetWindow(this), "New launcher", "", Data.UserLaunchers.Select(l => l.Name));
        if (name == null) return;
        var launcher = new Launcher { Name = name };
        Data.Launchers.Add(launcher);
        App.Instance.Save();
        _lastSelected = launcher.Id;
        Render();
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } launcher) return;
        ShowMenu((FrameworkElement)sender, null,
            ("Rename…", true, () => Rename(launcher)),
            ("Profile copies…", true, () => SetCopies(launcher)),
            (null, true, null),
            ("Delete launcher…", !Runs.IsActive(launcher), () => DeleteLauncher(launcher)));
    }

    private void Rename(Launcher launcher)
    {
        var name = NameDialog.Ask(Window.GetWindow(this), "Rename launcher", launcher.Name,
            Data.UserLaunchers.Where(l => l != launcher).Select(l => l.Name));
        if (name == null) return;
        launcher.Name = name;
        App.Instance.Save();
        Render();
    }

    private void SetCopies(Launcher launcher)
    {
        if (!CopiesDialog.Ask(Window.GetWindow(this), launcher, out var source) || source == launcher.CopyFromProfileId) return;
        launcher.CopyFromProfileId = source;
        App.Instance.Save();
        AltarLog.Info($"Profile copies for '{launcher.Name}': " + (Data.CopySourceOf(launcher)?.Name ?? "off"));

        var plain = launcher.Entries.Where(x => !x.HasOwnCopy && !x.IsGhost).ToList();
        if (source != null && plain.Count > 0 &&
            MessageBox.Show(Window.GetWindow(this),
                $"Give the {plain.Count} existing slot(s) their own copy of {Data.CopySourceOf(launcher)!.Name} too?\n\n" +
                "No: they keep their current profile. New slots get copies either way.",
                "Profile copies", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            foreach (var entry in plain)
            {
                try { ProfileCopies.Convert(launcher, entry); }
                catch (Exception ex)
                {
                    AltarLog.Error($"Couldn't make a profile copy for a slot in '{launcher.Name}': {ex.Message}");
                    MessageBox.Show(Window.GetWindow(this), ex.Message, "Profile copies", MessageBoxButton.OK, MessageBoxImage.Error);
                    break;
                }
            }
            App.Instance.Save();
        }
        Render();
    }

    private void ResetCopy(Launcher launcher, LauncherEntry entry)
    {
        var source = Data.CopySourceOf(launcher);
        if (source == null)
        {
            MessageBox.Show(Window.GetWindow(this), "This launcher has no source profile to copy from. Pick one under ⋯ → Profile copies.",
                "Reset profile", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(Window.GetWindow(this),
                $"Replace {entry.ProfileCopy}'s settings with a fresh copy of {source.Name}?\n\nChanges made in this copy are lost.",
                "Reset profile", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        try { ProfileCopies.Reset(launcher, entry); }
        catch (Exception ex)
        {
            AltarLog.Error($"Couldn't reset profile copy '{entry.ProfileCopy}': {ex.Message}");
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Reset profile", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteLauncher(Launcher launcher)
    {
        if (MessageBox.Show(Window.GetWindow(this),
                $"Delete {launcher.Name} and its {launcher.Entries.Count} slot(s), including their saved window positions?\n\n" +
                "Accounts, profiles and proxies are kept." +
                (launcher.Entries.Any(x => x.HasOwnCopy) ? " The slots' own profile copies are deleted." : ""),
                "Delete launcher", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        Data.Launchers.Remove(launcher);
        App.Instance.Save();
        foreach (var entry in launcher.Entries) ProfileCopies.Delete(entry);
        AltarLog.Info($"Deleted launcher '{launcher.Name}'");
        _lastSelected = null;
        Render();
    }

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } launcher) return;
        if (Runs.IsLaunching(launcher))
        {
            Runs.Stop(launcher);
            return;
        }

        if (Data.UserLaunchers.Any(l => l != launcher && Runs.IsActive(l)) &&
            MessageBox.Show(Window.GetWindow(this), "A launcher is already running. Launch anyway?", "Launch",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        try { await Runs.LaunchAsync(launcher); }
        catch (Exception ex)
        {
            AltarLog.Error($"Launching '{launcher.Name}' failed: {ex.Message}");
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Launch failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void CloseAll_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is { } launcher) await Runs.CloseAllAsync(launcher);
    }

    private void AddSlot_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } launcher) return;
        var entry = SlotDialog.Add(Window.GetWindow(this), launcher);
        if (entry == null) return;
        App.Instance.Save();
        Render();
    }

    private void EditSlot(Launcher launcher, LauncherEntry entry)
    {
        if (!SlotDialog.Edit(Window.GetWindow(this), launcher, entry)) return;
        Runs.ClearNote(entry);
        Sessions.ApplyEntryPlacement(entry);
        App.Instance.Save();
        Render();
    }

    private void RemoveSlot(Launcher launcher, LauncherEntry entry)
    {
        var name = Data.AccountOf(entry)?.DisplayName ?? "this empty slot";
        if (entry.HasOwnCopy && Sessions.LatestFor(entry) is { Exited: false })
        {
            MessageBox.Show(Window.GetWindow(this), $"Close {name}'s client first: its profile copy is in use.",
                "Remove slot", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(Window.GetWindow(this), $"Remove {name} from {launcher.Name}? Its saved window position goes too" +
                (entry.HasOwnCopy ? $", and its profile copy {entry.ProfileCopy} is deleted." : "."),
                "Remove slot", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        launcher.Entries.Remove(entry);
        App.Instance.Save();
        ProfileCopies.Delete(entry);
        Render();
    }

    private void Center_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SlotRow { Session: { } s }) Sessions.BringToCenter(s);
    }

    private async void Relaunch_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SlotRow row && Selected is { } launcher)
            await Runs.RelaunchAsync(launcher, row.Entry);
    }

    private async void X_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotRow { Session: { } s } row) return;
        if (s.Exited)
        {
            Sessions.Remove(s);
            Runs.ClearNote(row.Entry);
        }
        else await Sessions.CloseAsync(s);
    }

    private void SlotMore_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SlotRow row) SlotMenu((FrameworkElement)sender, row);
    }

    private void Slot_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SlotRow row) return;
        SlotMenu((FrameworkElement)sender, row);
        e.Handled = true;
    }

    private void Slot_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && (sender as FrameworkElement)?.Tag is SlotRow row && Selected is { } launcher)
            EditSlot(launcher, row.Entry);
    }

    private void SlotMenu(FrameworkElement anchor, SlotRow row)
    {
        if (Selected is not { } launcher) return;
        var index = launcher.Entries.IndexOf(row.Entry);
        var canCenter = row.Session is { Exited: false, Client: not null };
        ShowMenu(anchor, row.Entry.HasOwnCopy ? null : "Reset profile from source…",
            (p => Sessions.ApplyPreset(row.Session!, p), canCenter),
            ("Bring to center", canCenter, () => Sessions.BringToCenter(row.Session!)),
            ("Relaunch", row.RelaunchVisibility == Visibility.Visible, () => _ = Runs.RelaunchAsync(launcher, row.Entry)),
            (null, true, null),
            ("Edit slot…", true, () => EditSlot(launcher, row.Entry)),
            ("Move up", index > 0, () => Move(launcher, row.Entry, -1)),
            ("Move down", index < launcher.Entries.Count - 1, () => Move(launcher, row.Entry, +1)),
            ("Reset profile from source…", row.Session is not { Exited: false }, () => ResetCopy(launcher, row.Entry)),
            (null, true, null),
            ("Remove slot…", true, () => RemoveSlot(launcher, row.Entry)));
    }

    private void Move(Launcher launcher, LauncherEntry entry, int delta)
    {
        launcher.MoveEntry(entry, delta);
        App.Instance.Save();
        Render();
    }

    internal static void ShowMenu(FrameworkElement anchor, string? hide, params (string? Header, bool Enabled, Action? Click)[] items) =>
        ShowMenu(anchor, hide, null, items);

    internal static void ShowMenu(FrameworkElement anchor, string? hide, (Action<WindowPreset> Apply, bool Enabled)? applyPreset,
        params (string? Header, bool Enabled, Action? Click)[] items)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var presetsAdded = applyPreset is null;
        void AddPresets()
        {
            if (presetsAdded) return;
            presetsAdded = true;
            var sub = new MenuItem { Header = "Window preset", IsEnabled = applyPreset!.Value.Enabled };
            var presets = App.Instance.Data.Presets.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (presets.Count == 0) sub.Items.Add(new MenuItem { Header = "No presets yet (see Window presets)", IsEnabled = false });
            foreach (var p in presets)
            {
                var item = new MenuItem { Header = $"{p.Name}   {p.Summary}" };
                item.Click += (_, _) => applyPreset.Value.Apply(p);
                sub.Items.Add(item);
            }
            menu.Items.Add(sub);
        }
        foreach (var (header, enabled, click) in items)
        {
            if (header != null && header == hide) continue;
            if (header == null)
            {
                AddPresets();
                menu.Items.Add(new Separator { Style = (Style)Application.Current.Resources["MenuSeparator"] });
                continue;
            }
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            if (click != null) item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        AddPresets();
        menu.IsOpen = true;
    }
}
