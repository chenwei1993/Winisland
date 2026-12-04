using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace WinIsland.Controls;

/// <summary>
/// Draws the default output endpoint's real frequency spectrum as a smooth
/// waveform. The visualizer has no standalone loop: every band is driven by
/// captured audio from the current track.
/// </summary>
public sealed class AudioWaveform : FrameworkElement
{
    public static readonly DependencyProperty SpectrumProperty = DependencyProperty.Register(
        nameof(Spectrum), typeof(float[]), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(null, OnSpectrumChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(0d, OnLevelChanged));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(false, OnPlaybackChanged));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Stopwatch _clock = new();
    private readonly double[] _levelHistory = new double[40];
    private float[] _targetBands = Array.Empty<float>();
    private double[] _displayBands = Array.Empty<double>();
    private double _targetLevel;
    private double _displayLevel;
    private double _levelAccumulator;
    private int _levelWrite;
    private TimeSpan _lastFrame;
    private bool _rendering;

    public AudioWaveform()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => StartRendering();
        Unloaded += (_, _) => StopRendering();
    }

    public float[]? Spectrum
    {
        get => (float[]?)GetValue(SpectrumProperty);
        set => SetValue(SpectrumProperty, value);
    }

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    private static void OnSpectrumChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var waveform = (AudioWaveform)d;
        waveform._targetBands = e.NewValue is float[] values ? values : Array.Empty<float>();
        if (waveform._displayBands.Length != waveform._targetBands.Length)
        {
            waveform._displayBands = new double[waveform._targetBands.Length];
        }

        waveform.StartRendering();
    }

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var waveform = (AudioWaveform)d;
        var value = e.NewValue is double level && double.IsFinite(level) ? level : 0;
        waveform._targetLevel = Math.Clamp(value, 0d, 1d);
        waveform.StartRendering();
    }

    private static void OnPlaybackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AudioWaveform)d).StartRendering();
    }

    private void StartRendering()
    {
        if (_rendering || !IsLoaded)
        {
            return;
        }

        _clock.Restart();
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
        _rendering = true;
    }

    private void StopRendering()
    {
        if (!_rendering)
        {
            return;
        }

        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();
        _rendering = false;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        var delta = Math.Clamp((now - _lastFrame).TotalSeconds, 0d, 0.05d);
        _lastFrame = now;

        var targetLevel = IsPlaying ? _targetLevel : 0d;
        var levelResponse = targetLevel > _displayLevel
            ? 1d - Math.Exp(-delta * 30d)
            : 1d - Math.Exp(-delta * 9d);
        _displayLevel += (targetLevel - _displayLevel) * levelResponse;

        _levelAccumulator += delta;
        while (_levelAccumulator >= 0.03)
        {
            _levelAccumulator -= 0.03;
            _levelHistory[_levelWrite] = _displayLevel;
            _levelWrite = (_levelWrite + 1) % _levelHistory.Length;
        }

        if (_displayBands.Length > 0)
        {
            var count = Math.Min(_displayBands.Length, _targetBands.Length);
            for (var i = 0; i < _displayBands.Length; i++)
            {
                var target = IsPlaying && i < count ? _targetBands[i] : 0d;
                var response = target > _displayBands[i]
                    ? 1d - Math.Exp(-delta * 32d)
                    : 1d - Math.Exp(-delta * 10d);
                _displayBands[i] += (target - _displayBands[i]) * response;
            }
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 4 || height <= 4)
        {
            return;
        }

        const double padding = 1.5;
        var left = padding;
        var right = width - padding;
        var baseline = height * 0.82;
        var spectrumMaximum = _displayBands.Length > 0 ? _displayBands.Max() : 0d;
        var peakMaximum = _levelHistory.Max();
        var usePeakFallback = spectrumMaximum <= 0.001d && peakMaximum > 0.001d;
        var values = usePeakFallback ? _levelHistory : _displayBands;
        var maximum = usePeakFallback ? peakMaximum : spectrumMaximum;

        if (maximum <= 0.001d)
        {
            var idlePen = new Pen(Stroke, 1.1)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            drawingContext.PushOpacity(0.28);
            drawingContext.DrawLine(idlePen, new Point(left, baseline), new Point(right, baseline));
            drawingContext.Pop();
            return;
        }

        var count = values.Length;
        var points = new Point[count];
        var step = (right - left) / Math.Max(1, count - 1);
        for (var i = 0; i < count; i++)
        {
            var sampleIndex = usePeakFallback ? (_levelWrite + i) % values.Length : i;
            var value = Math.Pow(Math.Clamp(values[sampleIndex], 0d, 1d), 0.62d);
            points[i] = new Point(left + step * i, baseline - value * height * 0.72d);
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false, false);
            for (var i = 0; i < points.Length - 1; i++)
            {
                var p0 = points[Math.Max(0, i - 1)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Math.Min(points.Length - 1, i + 2)];
                context.BezierTo(
                    new Point(p1.X + (p2.X - p0.X) / 6d, p1.Y + (p2.Y - p0.Y) / 6d),
                    new Point(p2.X - (p3.X - p1.X) / 6d, p2.Y - (p3.Y - p1.Y) / 6d),
                    p2,
                    true,
                    true);
            }
        }

        geometry.Freeze();

        drawingContext.PushOpacity(0.16);
        drawingContext.DrawGeometry(null, new Pen(Stroke, 5) { LineJoin = PenLineJoin.Round }, geometry);
        drawingContext.Pop();

        var pen = new Pen(Stroke, 1.45)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();
        drawingContext.DrawGeometry(null, pen, geometry);
    }
}
