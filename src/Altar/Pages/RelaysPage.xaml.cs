using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class RelaysPage : UserControl
{
    private readonly HashSet<Guid> _busy = new();

    public RelaysPage()
    {
        InitializeComponent();
        App.Instance.RelaysChecked += Render;
        Unloaded += (_, _) => App.Instance.RelaysChecked -= Render;
        Render();
    }

    private sealed record Row(Proxy Proxy, string Name, string Port, string Listening, string Traffic, Brush Dot, bool CanStart);

    private void Render()
    {
        var statuses = App.Instance.RelayStatuses;
        var rows = App.Instance.Data.Proxies
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                var busy = _busy.Contains(p.Id);
                if (busy || !statuses.TryGetValue(p.Id, out var s))
                    return new Row(p, p.Name, $":{p.Port}", busy ? "Working…" : "Not checked", "", Brushes.Gray, !busy);
                return new Row(p, p.Name, $":{p.Port}",
                    s.Listening ? "✓ Listening" : "✗ Not listening",
                    s.Ok ? $"✓ Exit IP {s.ExitIp}" : (s.Listening ? "✗ " + s.Error : ""),
                    s.Ok ? Brush("#23A55A") : Brush("#DA373C"),
                    CanStart: true);
            })
            .ToList();

        Rows.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var checkedRows = App.Instance.Data.Proxies.Where(p => statuses.ContainsKey(p.Id)).ToList();
        Summary.Text = checkedRows.Count == 0
            ? ""
            : $"{checkedRows.Count(p => statuses[p.Id].Ok)} of {rows.Count} OK · checked {checkedRows.Max(p => statuses[p.Id].CheckedAt):HH:mm:ss}";
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        foreach (var p in App.Instance.Data.Proxies) _busy.Add(p.Id);
        Render();
        try { await App.Instance.CheckRelaysAsync(); }
        finally
        {
            _busy.Clear();
            RefreshButton.IsEnabled = true;
            Render();
        }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not Proxy proxy) return;
        _busy.Add(proxy.Id);
        Render();
        try
        {
            RelayCheck.StartRelay(proxy);
            for (var i = 0; i < 16 && !await RelayCheck.IsListeningAsync(proxy.Port); i++)
                await Task.Delay(500);
        }
        catch (Exception ex)
        {
            AltarLog.Error($"Starting relay for proxy '{proxy.Name}' failed: {ex.Message}");
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Start relay", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy.Remove(proxy.Id);
        }
        await App.Instance.CheckRelaysAsync(new[] { proxy });
    }

    private static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
}
