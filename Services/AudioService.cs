using System.Windows.Threading;
using WinIsland.Interop;

namespace WinIsland.Services;

public sealed class AudioService : IDisposable
{
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _meterPoll = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly DispatcherTimer _devicePoll = new() { Interval = TimeSpan.FromSeconds(2) };
    private CoreAudio.IAudioEndpointVolume? _endpoint;
    private CoreAudio.IAudioMeterInformation? _meter;
    private DateTime _nextRetry = DateTime.MinValue;
    private DateTime _meterNextRetry = DateTime.MinValue;
    private bool _muted;
    private float _volume;
    private float _peak;
    private bool _hasReading;
    private int _zeroStreak;
    private int _readFailures;
    private int _meterFailures;
    private string _deviceId = string.Empty;

    public bool IsAvailable => _endpoint is not null;
    public float Volume => _volume;
    public bool IsMuted => _muted;
    public float Peak => _peak;

    public event Action<float, bool>? Changed;
    public event Action<float>? PeakChanged;
    public event Action? DevicesChanged;

    public void Start()
    {
        TryInitialize();
        _poll.Tick += (_, _) => Poll();
        _poll.Start();
        _meterPoll.Tick += (_, _) => PollMeter();
        _meterPoll.Start();
        _devicePoll.Tick += (_, _) => PollDefaultDevice();
        _devicePoll.Start();
    }

    internal IReadOnlyList<CoreAudio.AudioEndpoint> GetOutputDevices()
    {
        return CoreAudio.GetRenderEndpoints();
    }

    internal bool SetDefaultDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        if (string.Equals(deviceId, _deviceId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!CoreAudio.SetDefaultRenderDevice(deviceId))
        {
            return false;
        }

        _deviceId = deviceId;
        ReinitializeEndpoint();
        DevicesChanged?.Invoke();
        return true;
    }

    private void TryInitialize()
    {
        if (_endpoint is null && DateTime.Now >= _nextRetry)
        {
            try
            {
                _endpoint = CoreAudio.CreateEndpointVolume();
                if (_endpoint is not null)
                {
                    _deviceId = CoreAudio.GetDefaultRenderDeviceId() ?? string.Empty;
                    var hrVolume = _endpoint.GetMasterVolumeLevelScalar(out var volume);
                    var hrMute = _endpoint.GetMute(out var muted);
                    if (hrVolume >= 0 && hrMute >= 0)
                    {
                        _readFailures = 0;
                        if (ApplyReading(volume, muted))
                        {
                            Changed?.Invoke(_volume, _muted);
                        }
                    }
                }
            }
            catch
            {
                _endpoint = null;
            }

            if (_endpoint is null)
            {
                _nextRetry = DateTime.Now.AddSeconds(5);
            }
        }

        if (_meter is null && DateTime.Now >= _meterNextRetry)
        {
            try
            {
                _meter = CoreAudio.CreateAudioMeterInformation();
                _meterFailures = 0;
            }
            catch
            {
                _meter = null;
            }

            if (_meter is null)
            {
                _meterNextRetry = DateTime.Now.AddSeconds(5);
            }
        }
    }

    private void Poll()
    {
        if (_endpoint is null)
        {
            TryInitialize();
            return;
        }

        try
        {
            var hrVolume = _endpoint.GetMasterVolumeLevelScalar(out var volume);
            var hrMute = _endpoint.GetMute(out var muted);
            if (hrVolume < 0 || hrMute < 0)
            {
                // A transient COM failure used to surface as "volume 0". Keep the
                // last good reading; if the endpoint stays broken, rebuild it.
                if (++_readFailures >= 5)
                {
                    _readFailures = 0;
                    ReinitializeEndpoint();
                }

                return;
            }

            _readFailures = 0;
            if (ApplyReading(volume, muted))
            {
                Changed?.Invoke(_volume, _muted);
            }
        }
        catch
        {
            _endpoint = null;
            _nextRetry = DateTime.Now.AddSeconds(3);
        }
    }

    private void PollMeter()
    {
        if (_meter is null)
        {
            TryInitialize();
            return;
        }

        try
        {
            if (_meter.GetPeakValue(out var peak) < 0)
            {
                if (++_meterFailures >= 5)
                {
                    _meterFailures = 0;
                    ReinitializeMeter();
                }

                return;
            }

            _meterFailures = 0;
            PublishPeak(peak);
        }
        catch
        {
            ReinitializeMeter();
        }
    }

    private void PublishPeak(float peak)
    {
        var level = NormalizePeak(peak);
        var changed = Math.Abs(level - _peak) > 0.006f ||
                      (level <= 0.0001f && _peak > 0.0001f);
        if (!changed)
        {
            return;
        }

        _peak = level;
        PeakChanged?.Invoke(_peak);
    }

    private static float NormalizePeak(float peak)
    {
        if (!float.IsFinite(peak) || peak <= 0)
        {
            return 0;
        }

        // Core Audio returns a linear peak. A perceptual curve keeps quiet
        // passages visible without making loud tracks slam into the ceiling.
        return MathF.Pow(Math.Clamp(peak, 0f, 1f), 0.55f);
    }

    /// <summary>
    /// Stores a reading and tells whether it should be published. A COM read can
    /// succeed with 0 while the endpoint reconfigures (device switch, Bluetooth
    /// profile change); publishing that used to flash the island 0% ↔ N%. A
    /// sudden 0 is therefore only accepted once it persists.
    /// </summary>
    private bool ApplyReading(float volume, bool muted)
    {
        volume = Math.Clamp(volume, 0f, 1f);

        if (volume <= 0.001f && !muted && _hasReading && _volume > 0.02f && ++_zeroStreak < 2)
        {
            return false;
        }

        _zeroStreak = 0;

        var changed = !_hasReading ||
                      Math.Abs(volume - _volume) > 0.004f ||
                      muted != _muted;
        _volume = volume;
        _muted = muted;
        _hasReading = true;
        return changed;
    }

    public void SetVolume(double scalar)
    {
        if (_endpoint is null)
        {
            return;
        }

        scalar = Math.Clamp(scalar, 0, 1);
        try
        {
            var context = Guid.Empty;
            if (_endpoint.SetMasterVolumeLevelScalar((float)scalar, ref context) < 0)
            {
                return;
            }

            _volume = (float)scalar;
            _hasReading = true;
            _zeroStreak = 0;
            if (_muted)
            {
                _endpoint.SetMute(false, ref context);
                _muted = false;
            }

            Changed?.Invoke(_volume, _muted);
        }
        catch
        {
            // Ignore endpoint failures.
        }
    }

    public void ToggleMute()
    {
        if (_endpoint is null)
        {
            return;
        }

        try
        {
            var context = Guid.Empty;
            _endpoint.SetMute(!_muted, ref context);
            _muted = !_muted;
            Changed?.Invoke(_volume, _muted);
        }
        catch
        {
            // Ignore endpoint failures.
        }
    }

    private void PollDefaultDevice()
    {
        var id = CoreAudio.GetDefaultRenderDeviceId();
        if (string.IsNullOrEmpty(_deviceId) ||
            string.IsNullOrEmpty(id) ||
            string.Equals(id, _deviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _deviceId = id;
        ReinitializeEndpoint();
        DevicesChanged?.Invoke();
    }

    private void ReinitializeEndpoint()
    {
        if (_endpoint is not null)
        {
            try
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(_endpoint);
            }
            catch
            {
                // Ignore.
            }

            _endpoint = null;
        }

        ReleaseMeter();

        _zeroStreak = 0;
        _nextRetry = DateTime.MinValue;
        TryInitialize();
    }

    private void ReinitializeMeter()
    {
        ReleaseMeter();
        _meterNextRetry = DateTime.MinValue;
        TryInitialize();
    }

    private void ReleaseMeter()
    {
        if (_meter is not null)
        {
            try
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(_meter);
            }
            catch
            {
                // Ignore.
            }

            _meter = null;
        }

        if (_peak > 0)
        {
            _peak = 0;
            PeakChanged?.Invoke(_peak);
        }
    }

    public void Dispose()
    {
        _poll.Stop();
        _meterPoll.Stop();
        _devicePoll.Stop();
        if (_endpoint is not null)
        {
            try
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(_endpoint);
            }
            catch
            {
                // Ignore.
            }

            _endpoint = null;
        }

        ReleaseMeter();
    }
}
