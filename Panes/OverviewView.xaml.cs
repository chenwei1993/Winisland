using System.Windows;
using System.Windows.Controls;
using EncoDeck.Core.State;

namespace WinIsland.Panes;

public partial class OverviewView : UserControl
{
    private bool _ready;

    public OverviewView()
    {
        InitializeComponent();
        Loaded += (_, _) => _ready = true;
        Unloaded += (_, _) => _ready = false;
    }

    private async void PlayPause_Click(object sender, RoutedEventArgs e) =>
        await App.Services.Media.TogglePlayPauseAsync();

    private async void Previous_Click(object sender, RoutedEventArgs e) =>
        await App.Services.Media.PreviousAsync();

    private async void Next_Click(object sender, RoutedEventArgs e) =>
        await App.Services.Media.NextAsync();

    private void Mute_Click(object sender, RoutedEventArgs e) => App.Services.Audio.ToggleMute();

    private void NoiseCancellation_Click(object sender, RoutedEventArgs e)
    {
        var buds = App.Services.Buds;
        buds.SetNoiseControl(buds.IsNoiseCancellation ? NoiseControlMode.Off : NoiseControlMode.NoiseCancellation);
    }

    private void Transparency_Click(object sender, RoutedEventArgs e)
    {
        var buds = App.Services.Buds;
        buds.SetNoiseControl(buds.IsNoiseTransparency ? NoiseControlMode.Off : NoiseControlMode.Transparency);
    }

    private void GameMode_Click(object sender, RoutedEventArgs e)
    {
        var buds = App.Services.Buds;
        if (buds.CanGameMode)
        {
            buds.GameMode = !buds.GameMode;
        }
    }

    private void DualDevice_Click(object sender, RoutedEventArgs e)
    {
        var buds = App.Services.Buds;
        if (buds.CanDualDevice)
        {
            buds.DualDevice = !buds.DualDevice;
        }
    }

    private void MoreControls_Click(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as MainWindow)?.NavigateToPane(10);

    private void Volume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || sender is not Slider slider ||
            (!slider.IsKeyboardFocusWithin && !slider.IsMouseCaptureWithin && !slider.IsStylusCaptureWithin))
        {
            return;
        }

        var audio = App.Services.Audio;
        var target = e.NewValue / 100d;
        if (Math.Abs(target - audio.Volume) > 0.01)
        {
            audio.SetVolume(target);
        }
    }
}
