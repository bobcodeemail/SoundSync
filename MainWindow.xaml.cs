using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using SoundSync.Network;
using SoundSync.ViewModels;

namespace SoundSync;

public partial class MainWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => EnableDarkTitleBar();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        Closed += (_, _) => _viewModel.Dispose();
    }

    private void EnableDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

            // Match #090B10 (COLORREF is 0x00BBGGRR)
            int captionColor = 0x00100B09;
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions
        }
    }

    private void OnStartStopClick(object sender, RoutedEventArgs e) => _viewModel.ToggleRouting();
    private void OnTestClick(object sender, RoutedEventArgs e) => _viewModel.ToggleTestClick();
    private void OnRefreshClick(object sender, RoutedEventArgs e) => _viewModel.RefreshDevices();
    private void OnWifiServerClick(object sender, RoutedEventArgs e) => _viewModel.ToggleWifiServer();
    private void OnCopyWifiUrlClick(object sender, RoutedEventArgs e) => _viewModel.CopyWifiUrl();

    private void OnOpenBluetoothSettingsClick(object sender, RoutedEventArgs e) =>
        OpenWindowsSettings("ms-settings:bluetooth");

    private void OnOpenSoundSettingsClick(object sender, RoutedEventArgs e) =>
        OpenWindowsSettings("ms-settings:sound");

    private static void OpenWindowsSettings(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch { }
    }

    private void OnMuteClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SpeakerViewModel spk }) spk.IsMuted = !spk.IsMuted;
    }

    private void OnDelayMinusClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SpeakerViewModel spk }) spk.DelayMs -= 5;
    }

    private void OnDelayPlusClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SpeakerViewModel spk }) spk.DelayMs += 5;
    }

    private void OnEqPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string preset }) _viewModel.ApplyEqPreset(preset);
    }

    private void OnPingWifiClientClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WifiClientViewModel client }) _viewModel.PingWifiClient(client.Id);
    }

    private void OnDisconnectWifiClientClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WifiClientViewModel client }) _viewModel.DisconnectWifiClient(client.Id);
    }

    private void OnMediaPrevClick(object sender, RoutedEventArgs e) => _viewModel.HandleMediaAction("prev");
    private void OnMediaPlayPauseClick(object sender, RoutedEventArgs e) => _viewModel.HandleMediaAction("playpause");
    private void OnMediaNextClick(object sender, RoutedEventArgs e) => _viewModel.HandleMediaAction("next");

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn) btn.IsEnabled = false;
        _viewModel.StatusText = "Checking GitHub for updates...";

        try
        {
            var result = await UpdateChecker.CheckForUpdateAsync();
            _viewModel.StatusText = result.Message;

            if (!result.Success)
            {
                MessageBox.Show(result.Message, "SoundSync Updates", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!result.IsUpdateAvailable)
            {
                MessageBox.Show(result.Message, "SoundSync Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string prompt = $"A new version of SoundSync is available!\n\n" +
                            $"Current: v{result.CurrentVersion}\n" +
                            $"Latest:  v{result.LatestVersion}\n\n" +
                            (string.IsNullOrWhiteSpace(result.ReleaseNotes) ? "" : $"{result.ReleaseNotes}\n\n") +
                            (result.ExeDownloadUrl != null
                                ? "Download and launch the new version now?"
                                : "Open the GitHub release page to download it?");

            var choice = MessageBox.Show(prompt, "Update Available", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (choice != MessageBoxResult.Yes) return;

            if (result.ExeDownloadUrl != null)
            {
                _viewModel.StatusText = $"Downloading SoundSync v{result.LatestVersion}...";
                string savedPath = await UpdateChecker.DownloadAndLaunchUpdateAsync(result.ExeDownloadUrl, result.LatestVersion);
                _viewModel.StatusText = $"Downloaded {savedPath} — launching new version...";
                Close();
            }
            else if (!string.IsNullOrEmpty(result.ReleaseUrl))
            {
                Process.Start(new ProcessStartInfo(result.ReleaseUrl) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Update error: {ex.Message}";
            MessageBox.Show($"Could not complete update: {ex.Message}", "SoundSync Updates", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (sender is Button b) b.IsEnabled = true;
        }
    }
}
