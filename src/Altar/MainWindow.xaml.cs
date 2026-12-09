using System.Windows;
using System.Windows.Controls;
using Altar.Pages;

namespace Altar;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        RestorePlacement();
        Closing += (_, _) => SavePlacement();
        Loaded += (_, _) => Window_StateChanged(this, EventArgs.Empty);
        AltDragBox.IsChecked = App.Instance.Data.Settings.AltDragEnabled;
        _ready = true;
        ShowPage("QuickLaunch");
    }

    private readonly bool _ready;

    private void RestorePlacement()
    {
        var settings = App.Instance.Data.Settings;
        if (settings.AltarWindow is not { } p) return;
        var screen = new Altar.Core.Model.WindowPlacement((int)SystemParameters.VirtualScreenLeft, (int)SystemParameters.VirtualScreenTop,
            (int)SystemParameters.VirtualScreenWidth, (int)SystemParameters.VirtualScreenHeight);
        if (!Altar.Core.Tracking.WindowControl.IsGrabbable(p, new[] { screen })) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = p.X;
        Top = p.Y;
        Width = Math.Max(MinWidth, p.Width);
        Height = Math.Max(MinHeight, p.Height);
        if (settings.AltarWindowMaximized) WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (r.IsEmpty || r.Width <= 0) return;
        var settings = App.Instance.Data.Settings;
        settings.AltarWindow = new Altar.Core.Model.WindowPlacement((int)Math.Round(r.X), (int)Math.Round(r.Y),
            (int)Math.Round(r.Width), (int)Math.Round(r.Height));
        settings.AltarWindowMaximized = WindowState == WindowState.Maximized;
        App.Instance.Save();
    }

    private void AltDrag_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var on = AltDragBox.IsChecked == true;
        App.Instance.Data.Settings.AltDragEnabled = on;
        App.Instance.AltDrag.Enabled = on;
        App.Instance.Save();
        Altar.Core.Launching.AltarLog.Info($"Ctrl+Alt+drag turned {(on ? "on" : "off")}");
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        var max = WindowState == WindowState.Maximized;
        var over = SystemParameters.WindowResizeBorderThickness;
        Frame.BorderThickness = max ? new Thickness(over.Left + 4, over.Top + 4, over.Right + 4, over.Bottom + 4) : new Thickness(1);
        Frame.BorderBrush = (System.Windows.Media.Brush)FindResource(max ? "BgSidebar" : "Border");
        MaxButton.Content = max ? "" : "";
        MaxButton.ToolTip = max ? "Restore" : "Maximize";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, max ? "Restore window" : "Maximize window");
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string page } && PageHost != null)
            ShowPage(page);
    }

    private void ShowPage(string page)
    {
        PageHost.Content = page switch
        {
            "Launchers" => new LaunchersPage(),
            "QuickLaunch" => new QuickLaunchPage(),
            "Presets" => new PresetsPage(),
            "Accounts" => new AccountsPage(),
            "Profiles" => new ProfilesPage(),
            "Proxies" => new ProxiesPage(),
            "Relays" => new RelaysPage(),
            "Settings" => new SettingsPage(),
            _ => Placeholder(page),
        };
    }

    private static UIElement Placeholder(string page) => new StackPanel
    {
        Children =
        {
            new TextBlock { Text = page, Style = (Style)Application.Current.Resources["PageTitle"] },
            new TextBlock { Text = "Not built yet.", Style = (Style)Application.Current.Resources["Muted"] },
        },
    };
}
