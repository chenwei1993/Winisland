using System.Windows;
using System.Windows.Threading;
using NAudio.Dsp;
using NAudio.Wave;

namespace WinIsland.Services;

/// <summary>
/// Captures the default render endpoint through WASAPI loopback and turns the
/// real output signal into a small log-frequency spectrum for the island UI.
/// </summary>
public sealed class AudioSpectrumService : IDisposable
{
    public const int BandCount = 40;

    private const int FftLength = 1024;
    private const int FftPower = 10;
    private const int RingLength = 16384;

    private readonly AudioService _audio;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly object _sync = new();
    private readonly float[] _ring = new float[RingLength];
    private readonly double[] _hann = new double[FftLength];
    private readonly Complex[] _fft = new Complex[FftLength];
    private readonly float[] _smoothed = new float[BandCount];
    private readonly float[] _window = new float[FftLength];
    private readonly float[] _published = new float[BandCount];
    private WasapiLoopbackCapture? _capture;
    private int _ringWrite;
    private int _ringCount;
    private int _sampleRate = 48000;
    private DateTime _retryAfter = DateTime.MinValue;
    private bool _disposed;

    public AudioSpectrumService(AudioService audio)
    {
        _audio = audio;
        for (var i = 0; i < FftLength; i++)
        {
            _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftLength - 1));
        }
    }

    public event Action<float[]>? SpectrumChanged;

    public void Start()
    {
        if (_disposed)
        {
            return;
        }

        _audio.DevicesChanged += Restart;
        _poll.Tick += (_, _) => Poll();
        _poll.Start();
        TryStartCapture();
    }

    private void Restart()
    {
        if (_disposed)
        {
            return;
        }

        StopCapture();
        _retryAfter = DateTime.MinValue;
        TryStartCapture();
    }

    private void TryStartCapture()
    {
        if (_disposed || _capture is not null || DateTime.Now < _retryAfter)
        {
            return;
        }

        WasapiLoopbackCapture? capture = null;
        try
        {
            capture = new WasapiLoopbackCapture();
            capture.DataAvailable += Capture_DataAvailable;
            capture.RecordingStopped += Capture_RecordingStopped;

            lock (_sync)
            {
                _ringWrite = 0;
                _ringCount = 0;
                _sampleRate = Math.Max(8000, capture.WaveFormat.SampleRate);
            }

            _capture = capture;
            capture.StartRecording();
        }
        catch
        {
            if (capture is not null)
            {
                capture.DataAvailable -= Capture_DataAvailable;
                capture.RecordingStopped -= Capture_RecordingStopped;
                capture.Dispose();
            }

            _capture = null;
            _retryAfter = DateTime.Now.AddSeconds(3);
        }
    }

    private void Capture_DataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || sender is not WasapiLoopbackCapture capture)
        {
            return;
        }

        var format = capture.WaveFormat;
        var channels = Math.Max(1, format.Channels);
        var bytesPerSample = format.BitsPerSample / 8;
        var frameSize = bytesPerSample * channels;
        if (bytesPerSample <= 0 || frameSize <= 0)
        {
            return;
        }

        lock (_sync)
        {
            for (var offset = 0; offset + frameSize <= e.BytesRecorded; offset += frameSize)
            {
                var mixed = 0f;
                for (var channel = 0; channel < channels; channel++)
                {
                    mixed += ReadSample(e.Buffer, offset + channel * bytesPerSample, format);
                }

                _ring[_ringWrite] = mixed / channels;
                _ringWrite = (_ringWrite + 1) % RingLength;
                if (_ringCount < RingLength)
                {
                    _ringCount++;
                }
            }
        }
    }

    private void Capture_RecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        dispatcher?.BeginInvoke(new Action(() =>
        {
            if (_disposed)
            {
                return;
            }

            StopCapture();
            _retryAfter = DateTime.Now.AddSeconds(1);
        }));
    }

    private void Poll()
    {
        if (_disposed)
        {
            return;
        }

        if (_capture is null)
        {
            TryStartCapture();
        }

        lock (_sync)
        {
            if (_ringCount < FftLength)
            {
                return;
            }

            var start = (_ringWrite - FftLength + RingLength) % RingLength;
            for (var i = 0; i < FftLength; i++)
            {
                _window[i] = _ring[(start + i) % RingLength];
            }
        }

        Analyze(_window, _sampleRate);
    }

    private void Analyze(float[] samples, int sampleRate)
    {
        for (var i = 0; i < FftLength; i++)
        {
            _fft[i].X = (float)(samples[i] * _hann[i]);
            _fft[i].Y = 0;
        }

        FastFourierTransform.FFT(true, FftPower, _fft);

        const double minFrequency = 55;
        var maxFrequency = Math.Min(16000, sampleRate * 0.5 - 1);
        var ratio = maxFrequency / minFrequency;
        var nyquistScale = FftLength / (double)sampleRate;

        for (var band = 0; band < BandCount; band++)
        {
            var low = minFrequency * Math.Pow(ratio, band / (double)BandCount);
            var high = minFrequency * Math.Pow(ratio, (band + 1d) / BandCount);
            var firstBin = Math.Clamp((int)Math.Floor(low * nyquistScale), 1, FftLength / 2 - 1);
            var lastBin = Math.Clamp((int)Math.Ceiling(high * nyquistScale), firstBin + 1, FftLength / 2);

            var energy = 0d;
            for (var bin = firstBin; bin < lastBin; bin++)
            {
                var magnitude = Math.Sqrt(_fft[bin].X * _fft[bin].X + _fft[bin].Y * _fft[bin].Y);
                energy += magnitude * magnitude;
            }

            var rms = Math.Sqrt(energy / Math.Max(1, lastBin - firstBin));
            var decibels = 20 * Math.Log10(rms + 1e-7);
            var level = Math.Clamp((decibels + 72) / 34, 0, 1);
            level = Math.Pow(level, 1.25) * (1 + band / (double)BandCount * 0.45);

            var previous = _smoothed[band];
            var response = level > previous ? 0.62f : 0.16f;
            _smoothed[band] = (float)Math.Clamp(previous + (level - previous) * response, 0, 1);
        }

        Array.Copy(_smoothed, _published, BandCount);
        SpectrumChanged?.Invoke((float[])_published.Clone());
    }

    private static float ReadSample(byte[] buffer, int offset, WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            return BitConverter.ToSingle(buffer, offset);
        }

        return format.BitsPerSample switch
        {
            16 => BitConverter.ToInt16(buffer, offset) / 32768f,
            24 => Read24Bit(buffer, offset) / 8388608f,
            32 => BitConverter.ToInt32(buffer, offset) / 2147483648f,
            _ => 0f
        };
    }

    private static int Read24Bit(byte[] buffer, int offset)
    {
        var value = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
        return (value & 0x800000) != 0 ? value | unchecked((int)0xFF000000) : value;
    }

    private void StopCapture()
    {
        var capture = _capture;
        _capture = null;
        if (capture is null)
        {
            return;
        }

        capture.DataAvailable -= Capture_DataAvailable;
        capture.RecordingStopped -= Capture_RecordingStopped;
        try
        {
            capture.StopRecording();
        }
        catch
        {
            // The device may already have gone away.
        }

        capture.Dispose();

        lock (_sync)
        {
            _ringWrite = 0;
            _ringCount = 0;
        }

        Array.Clear(_smoothed);
        Array.Clear(_published);
        SpectrumChanged?.Invoke((float[])_published.Clone());
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _poll.Stop();
        _audio.DevicesChanged -= Restart;
        StopCapture();
    }
}
