using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Altar.Core.Launching;
using Altar.Core.Model;
using Altar.Core.Tracking;

namespace Altar.Pages;

public partial class QuickLaunchPage : UserControl
{
    private static AltarData Data => App.Instance.Data;
    private static ClientSessions Sessions => App.Instance.Sessions;
    private static LauncherRuns Runs => App.Instance.Runs;
    private static Launcher Bar => Data.Hotbar;

    private static readonly Brush Green = (Brush)new BrushConverter().ConvertFromString("#23A55A")!;

    private readonly DispatcherTimer _scan = new() { Interval = TimeSpan.FromSeconds(2) };
    private string _othersKey = "";

    public QuickLaunchPage()
    {
        InitializeComponent();
        Sessions.Changed += Render;
        Runs.Changed += Render;
        App.Instance.RelaysChecked += Render;
        _scan.Tick += (_, _) => RenderOthers();
        _scan.Start();
        Unloaded += (_, _) =>
        {
            _scan.Stop();
            Sessions.Changed -= Render;
            Runs.Changed -= Render;
            App.Instance.RelaysChecked -= Render;
        };
        Render();
    }

    private sealed record Tile(LauncherEntry Entry, string Account, Brush AccountBrush, string Details, Brush Dot, string Tip)
    {
        public bool Equals(Tile? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public override string ToString() => $"Hotbar {Account} {Details}";
    }

    private sealed record OtherRow(OtherClient Client, string Name, string Details, string State, Brush StateBrush, Brush Dot)
    {
        public bool Equals(OtherRow? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public override string ToString() => $"Other {Name}";
    }

    private void Render()
    {
        var rows = Bar.Entries.Select(e => LaunchersPage.Row(e, 0)).ToList();
        Hotbar.ItemsSource = rows.Select(r => new Tile(r.Entry, r.Account, r.AccountBrush, r.Details, r.Dot,
            $"{r.State}\nClick: {(r.Session is { Exited: false } ? "bring to front" : "launch")} · right-click: more")).ToList();
        HotbarEmpty.Visibility = Bar.Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var active = rows.Where(r => r.Session != null || Runs.NoteFor(r.Entry) != null).ToList();
        HotbarRunning.ItemsSource = active;
        HotbarRunningHeader.Visibility = active.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        _othersKey = "";
        RenderOthers();
    }

    private void RenderOthers()
    {
        var tracked = Sessions.All.Where(s => !s.Exited && s.Client != null).Select(s => s.Client!.ClientPid).ToHashSet();
        IReadOnlyList<OtherClient> found;
        try { found = OtherClients.Find(Win32SystemView.Instance, tracked); }
        catch (Exception ex) { AltarLog.Error($"Looking for other RuneLites failed: {ex.Message}"); return; }

        var key = string.Join("|", found.Select(c => $"{c.Pid}:{c.Window}:{c.Name}"));
        if (key == _othersKey) return;
        _othersKey = key;
        var fg = (Brush)Application.Current.Resources["Fg"];
        Others.ItemsSource = found.Select(c => new OtherRow(c, c.Name ?? "(not logged in)",
            $"pid {c.Pid} · not from a launcher", "Running", fg, Green)).ToList();
        OthersEmpty.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Hotbar_Wheel(object sender, MouseWheelEventArgs e)
    {
        HotbarScroll.ScrollToHorizontalOffset(HotbarScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void AddHotbar_Click(object sender, RoutedEventArgs e)
    {
        if (SlotDialog.Add(Window.GetWindow(this), Bar) == null) return;
        App.Instance.Save();
        Render();
        HotbarScroll.ScrollToRightEnd();
    }

    private async void Tile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Tile t) return;
        if (Sessions.LatestFor(t.Entry) is { Exited: false } live)
        {
            if (live.Client is { } c) WindowControl.BringToFront(c.Window);
            return;
        }
        await Runs.LaunchSlotAsync(Bar, t.Entry);
    }

    private void Tile_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Tile t) Menu((FrameworkElement)sender, t.Entry);
        e.Handled = true;
    }

    private void Row_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LaunchersPage.SlotRow r) Menu((FrameworkElement)sender, r.Entry);
        e.Handled = true;
    }

    private void Menu(FrameworkElement anchor, LauncherEntry entry)
    {
        var index = Bar.Entries.IndexOf(entry);
        var session = Sessions.LatestFor(entry);
        var live = session is { Exited: false };
        LaunchersPage.ShowMenu(anchor, null,
            (p => Sessions.ApplyPreset(session!, p), live && session!.Client != null),
            live ? ("Bring to front", session!.Client != null, () => WindowControl.BringToFront(session.Client!.Window))
                 : ("Launch", !Runs.IsRelaunching(entry), () => _ = Runs.LaunchSlotAsync(Bar, entry)),
            ("Bring to center", live && session!.Client != null, () => Sessions.BringToCenter(session!)),
            (null, true, null),
            ("Edit…", true, () => Edit(entry)),
            ("Move left", index > 0, () => Move(entry, -1)),
            ("Move right", index < Bar.Entries.Count - 1, () => Move(entry, +1)),
            (null, true, null),
            ("Remove from hotbar…", true, () => Remove(entry)));
    }

    private void Edit(LauncherEntry entry)
    {
        if (!SlotDialog.Edit(Window.GetWindow(this), Bar, entry)) return;
        Runs.ClearNote(entry);
        Sessions.ApplyEntryPlacement(entry);
        App.Instance.Save();
        Render();
    }

    private void Move(LauncherEntry entry, int delta)
    {
        Bar.MoveEntry(entry, delta);
        App.Instance.Save();
        Render();
    }

    private void Remove(LauncherEntry entry)
    {
        var name = Data.AccountOf(entry)?.DisplayName ?? "this button";
        if (MessageBox.Show(Window.GetWindow(this), $"Remove {name} ({Data.ProfileOf(entry)?.Name ?? "deleted profile"}) from the hotbar? " +
                "Its saved window position goes too. A running client keeps running.",
                "Remove from hotbar", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        Bar.Entries.Remove(entry);
        App.Instance.Save();
        Render();
    }

    private void Center_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LaunchersPage.SlotRow { Session: { } s }) Sessions.BringToCenter(s);
    }

    private async void Relaunch_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LaunchersPage.SlotRow row) await Runs.RelaunchAsync(Bar, row.Entry);
    }

    private async void X_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not LaunchersPage.SlotRow row) return;
        if (row.Session is { Exited: true } done) { Sessions.Remove(done); Runs.ClearNote(row.Entry); }
        else if (row.Session is { } s) await Sessions.CloseAsync(s);
        else Runs.ClearNote(row.Entry);
    }

    private void OtherCenter_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not OtherRow r) return;
        var p = WindowControl.BringToCenter(r.Client.Window);
        AltarLog.Info(p is null ? $"Bring to center: other RuneLite '{r.Name}' is gone"
            : $"Brought other RuneLite '{r.Name}' (pid {r.Client.Pid}) to center");
        _othersKey = "";
        RenderOthers();
    }

    private void Other_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not OtherRow r) return;
        e.Handled = true;
        LaunchersPage.ShowMenu((FrameworkElement)sender, null,
            (p => ApplyToOther(r, p), true),
            ("Bring to center", true, () => OtherCenter_Click(sender, new RoutedEventArgs())),
            (null, true, null),
            ("Close", true, () => OtherX_Click(sender, new RoutedEventArgs())));
    }

    private static void ApplyToOther(OtherRow r, WindowPreset preset)
    {
        var p = WindowControl.OnScreen(preset.PlaceFrom(WindowControl.GetPlacement(r.Client.Window), WindowControl.PrimaryWorkArea()),
            WindowControl.MonitorWorkAreas());
        if (WindowControl.ApplyPlacement(r.Client.Window, p))
            AltarLog.Info($"Applied {preset} to other RuneLite '{r.Name}' (pid {r.Client.Pid})");
    }

    private void OtherX_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not OtherRow r) return;
        if (WindowControl.RequestClose(r.Client.Window))
            AltarLog.Info($"Asked other RuneLite '{r.Name}' (pid {r.Client.Pid}) to close");
    }
}
