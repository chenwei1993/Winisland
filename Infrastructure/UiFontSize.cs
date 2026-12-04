using System.Globalization;
using System.Windows;

namespace WinIsland.Infrastructure;

/// <summary>
/// Applies one global font scale through the shared FontSize resources in
/// Theme.xaml. Every XAML font reference is dynamic, so switching modes updates
/// all pages exactly once, including templates and pages created later.
/// </summary>
public static class UiFontSize
{
    private static readonly double[] BaseSizes =
    [
        7.5, 7.8, 8, 8.5, 9, 9.5, 10, 10.5, 11, 11.5,
        12, 12.5, 13, 13.5, 14, 14.5, 15, 15.5, 16, 17,
        18, 19, 20, 21, 23, 24, 27, 28, 29, 31.5,
        32, 33.5, 34, 46, 54, 58
    ];

    private static double _scale = 1.0;

    public static void Initialize()
    {
        ApplyAll();
    }

    public static void ApplyMode(int mode)
    {
        _scale = mode switch
        {
            0 => 0.9,
            2 => 1.12,
            _ => 1.0
        };

        ApplyAll();
    }

    public static void ApplyAll()
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        foreach (var baseSize in BaseSizes)
        {
            resources[Key(baseSize)] = baseSize * _scale;
        }
    }

    private static string Key(double value) =>
        "FontSize" + value.ToString("0.#####", CultureInfo.InvariantCulture).Replace('.', '_');
}