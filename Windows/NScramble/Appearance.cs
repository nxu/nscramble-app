using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace NScramble;

/// <summary>Light/dark preference, as App/Sources/Appearance.swift. <see cref="System"/> follows the Windows setting.</summary>
internal enum AppearanceMode
{
    System,
    Light,
    Dark,
}

internal static class AppearanceModeExtensions
{
    /// <summary>The mode saved as <paramref name="value"/> (the Mac's raw values: system, light, dark), or System.</summary>
    public static AppearanceMode Parse(string? value) =>
        Enum.TryParse<AppearanceMode>(value, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : AppearanceMode.System;

    public static string RawValue(this AppearanceMode mode) => mode.ToString().ToLowerInvariant();

    public static string Title(this AppearanceMode mode) => mode.ToString();

    /// <summary>Segoe Fluent Icons: half-filled circle, sun, moon (the Mac's SF Symbols).</summary>
    public static string Glyph(this AppearanceMode mode) => mode switch
    {
        AppearanceMode.Light => "\uE706",
        AppearanceMode.Dark => "\uE708",
        _ => "\uE7A1",
    };

    /// <summary>System → Light → Dark → System.</summary>
    public static AppearanceMode Next(this AppearanceMode mode) => mode switch
    {
        AppearanceMode.System => AppearanceMode.Light,
        AppearanceMode.Light => AppearanceMode.Dark,
        _ => AppearanceMode.System,
    };

    public static ElementTheme ElementTheme(this AppearanceMode mode) => mode switch
    {
        AppearanceMode.Light => Microsoft.UI.Xaml.ElementTheme.Light,
        AppearanceMode.Dark => Microsoft.UI.Xaml.ElementTheme.Dark,
        _ => Microsoft.UI.Xaml.ElementTheme.Default,
    };

    /// <summary>For the caption buttons, which don't follow the content's theme on their own.</summary>
    public static TitleBarTheme TitleBarTheme(this AppearanceMode mode) => mode switch
    {
        AppearanceMode.Light => Microsoft.UI.Windowing.TitleBarTheme.Light,
        AppearanceMode.Dark => Microsoft.UI.Windowing.TitleBarTheme.Dark,
        _ => Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode,
    };
}
