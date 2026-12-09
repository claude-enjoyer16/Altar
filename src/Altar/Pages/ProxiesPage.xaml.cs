using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class ProxiesPage : UserControl
{
    private static AltarData Data => App.Instance.Data;

    public ProxiesPage()
    {
        InitializeComponent();
        Refresh();
    }

    private Proxy? Selected => List.SelectedItem as Proxy;

    private void Refresh(Proxy? select = null)
    {
        List.ItemsSource = null;
        List.ItemsSource = Data.Proxies.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        List.SelectedItem = select;
        EmptyText.Visibility = Data.Proxies.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        var proxy = new Proxy();
        if (!ProxyDialog.Show(Window.GetWindow(this), proxy, isNew: true)) return;
        Data.Proxies.Add(proxy);
        App.Instance.Save();
        Refresh(proxy);
        _ = App.Instance.CheckRelaysAsync(new[] { proxy });
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } proxy) return;
        if (!ProxyDialog.Show(Window.GetWindow(this), proxy, isNew: false)) return;
        App.Instance.RelayStatuses.Remove(proxy.Id);
        App.Instance.Save();
        Refresh(proxy);
        _ = App.Instance.CheckRelaysAsync(new[] { proxy });
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } proxy) return;

        var usedBy = Data.LaunchersUsingProxy(proxy.Id);
        var message = usedBy.Count == 0
            ? $"Delete {proxy.Name}? (Altar never stops or deletes the relay itself.)"
            : $"{proxy.Name} is used in: {string.Join(", ", usedBy.Select(l => l.Name))}.\n\n" +
              "Deleting it blocks those slots (marked in red) until each is given another proxy or set to No proxy. " +
              "They never launch unproxied by themselves. The rest of those launchers still launch.\n\nDelete anyway?";
        if (MessageBox.Show(Window.GetWindow(this), message, "Delete proxy", MessageBoxButton.YesNo,
                usedBy.Count == 0 ? MessageBoxImage.Question : MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        Data.DeleteProxy(proxy.Id);
        Altar.Core.Launching.AltarLog.Info($"Deleted proxy '{proxy.Name}' (used in {usedBy.Count} launcher(s))");
        App.Instance.RelayStatuses.Remove(proxy.Id);
        App.Instance.Save();
        Refresh();
    }
}
