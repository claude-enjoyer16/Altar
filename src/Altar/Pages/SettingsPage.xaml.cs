using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Altar.Core.Launching;
using Altar.Core.Model;
using Microsoft.Win32;

namespace Altar.Pages;

public partial class SettingsPage : UserControl
{
    public const int MaxDelaySeconds = 300;

    private static Settings S => App.Instance.Data.Settings;

    public SettingsPage()
    {
        InitializeComponent();
        PathBox.Text = S.RuneLitePath;
        DelayBox.Text = S.LaunchDelaySeconds.ToString();
        HangBox.Text = S.HangSeconds.ToString();
        LogPath.Text = AltarLog.FilePath;
        LiveResizeBox.IsChecked = S.AltDragLiveResize;
        AccelOffBox.IsChecked = S.Java2DAccelerationOff;
        ShowPathStatus();
    }

    private void ShowPathStatus() =>
        PathStatus.Text = File.Exists(S.RuneLitePath) ? "Found." : "Not found: launches will fail until this points at RuneLite.exe.";

    private void SetPath(string path)
    {
        path = path.Trim().Trim('"');
        PathBox.Text = path;
        if (path.Length == 0 || path == S.RuneLitePath) { PathBox.Text = S.RuneLitePath; ShowPathStatus(); return; }
        S.RuneLitePath = path;
        App.Instance.Save();
        AltarLog.Info($"RuneLite path set to {path}");
        ShowPathStatus();
    }

    private void Path_LostFocus(object sender, RoutedEventArgs e) => SetPath(PathBox.Text);

    private void DefaultPath_Click(object sender, RoutedEventArgs e) => SetPath(Settings.DefaultRuneLitePath);

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "RuneLite.exe", Filter = "RuneLite.exe|RuneLite.exe|Programs (*.exe)|*.exe" };
        var dir = Path.GetDirectoryName(S.RuneLitePath);
        if (Directory.Exists(dir)) dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) SetPath(dlg.FileName);
    }

    private void Delay_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(DelayBox.Text.Trim(), out var s) || s < 0 || s > MaxDelaySeconds)
        {
            DelayBox.Text = S.LaunchDelaySeconds.ToString();
        HangBox.Text = S.HangSeconds.ToString();
            DelayHint.Text = $"Must be a whole number from 0 to {MaxDelaySeconds}. Kept {S.LaunchDelaySeconds} s.";
            return;
        }
        DelayHint.Text = "Wait between starting each client of a launcher (0–300).";
        if (s == S.LaunchDelaySeconds) return;
        S.LaunchDelaySeconds = s;
        App.Instance.Save();
        AltarLog.Info($"Launch delay set to {s} s");
    }

    public const int MaxHangSeconds = 120;
    private const string HangHintText = "A client that doesn't respond this long turns red with Relaunch (1–120).";

    private void Hang_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(HangBox.Text.Trim(), out var s) || s < 1 || s > MaxHangSeconds)
        {
            HangBox.Text = S.HangSeconds.ToString();
            HangHint.Text = $"Must be a whole number from 1 to {MaxHangSeconds}. Kept {S.HangSeconds} s.";
            return;
        }
        HangHint.Text = HangHintText;
        if (s == S.HangSeconds) return;
        S.HangSeconds = s;
        App.Instance.Save();
        AltarLog.Info($"Not-responding threshold set to {s} s");
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(AltarLog.FilePath)) AltarLog.Info("Log opened from Settings");
            Process.Start(new ProcessStartInfo(AltarLog.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Open log", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LiveResize_Changed(object sender, RoutedEventArgs e)
    {
        var on = LiveResizeBox.IsChecked == true;
        if (on == S.AltDragLiveResize) return;
        S.AltDragLiveResize = on;
        App.Instance.AltDrag.LiveResize = on;
        App.Instance.Save();
        AltarLog.Info($"Ctrl+Alt+drag resize set to {(on ? "live" : "outline")}");
    }

    private void AccelOff_Changed(object sender, RoutedEventArgs e)
    {
        var on = AccelOffBox.IsChecked == true;
        if (on == S.Java2DAccelerationOff) return;
        S.Java2DAccelerationOff = on;
        App.Instance.Save();
        AltarLog.Info($"Java 2D acceleration for new clients turned {(on ? "off" : "on (RuneLite's default)")}");
    }
}
