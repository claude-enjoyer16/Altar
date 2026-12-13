using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Altar.Core.Model;
using Altar.Core.Storage;

namespace Altar;

public partial class App : Application
{
    private const string MutexName = @"Local\Altar.SingleInstance";
    private Mutex? _instanceMutex;

    public DataStore Store { get; private set; } = null!;
    public AltarData Data { get; private set; } = null!;

    public static App Instance => (App)Current;

    public ClientSessions Sessions { get; } = new();

    public LauncherRuns Runs { get; } = new();

    public Altar.Core.Launching.RuneLiteHome RuneLiteHome { get; } =
        Environment.GetEnvironmentVariable("ALTAR_RUNELITE_HOME") is { Length: > 0 } h
            ? new(h, Altar.Core.Launching.RuneLiteHome.Default().MainRuneLite)
            : Altar.Core.Launching.RuneLiteHome.Default();

    public Altar.Core.Tracking.AltDragHook AltDrag { get; private set; } = null!;

    public Dictionary<Guid, Altar.Core.Launching.RelayStatus> RelayStatuses { get; } = new();

    public event Action? RelaysChecked;

    public async Task CheckRelaysAsync(IEnumerable<Proxy>? proxies = null)
    {
        var results = await Altar.Core.Launching.RelayCheck.CheckAllAsync((proxies ?? Data.Proxies).ToList());
        foreach (var (id, status) in results) RelayStatuses[id] = status;
        RelaysChecked?.Invoke();
    }

    public void Save()
    {
        try { Store.Save(Data); }
        catch (Exception ex)
        {
            Altar.Core.Launching.AltarLog.Error($"Saving data failed: {ex.Message}");
            MessageBox.Show($"Could not save {Store.FilePath}:\n{ex.Message}", "Altar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            BringExistingInstanceForward();
            Shutdown();
            return;
        }

        Store = DataStore.Default();
        try
        {
            Data = Store.Load();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not read {Store.FilePath}:\n{ex.Message}", "Altar", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(DarkenTitleBar));

        AltDrag = new Altar.Core.Tracking.AltDragHook(Data.Settings.AltDragEnabled) { LiveResize = Data.Settings.AltDragLiveResize };

        try { Sessions.AdoptStillRunning(Data); }
        catch (Exception ex) { Altar.Core.Launching.AltarLog.Error($"Re-adopting running clients failed: {ex.Message}"); }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        _ = CheckRelaysAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AltDrag?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static void BringExistingInstanceForward()
    {
        var current = Process.GetCurrentProcess();
        var other = Process.GetProcessesByName(current.ProcessName).FirstOrDefault(p => p.Id != current.Id);
        var hwnd = other?.MainWindowHandle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        SetForegroundWindow(hwnd);
    }

    private static void DarkenTitleBar(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w || w is MainWindow) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        int on = 1, caption = 0x00221F1E , text = 0x00E1DEDB ;
        DwmSetWindowAttribute(hwnd, 20 , ref on, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35 , ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36 , ref text, sizeof(int));
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int SW_RESTORE = 9;
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
}
