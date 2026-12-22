using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace NScramble;

/// <summary>
/// Theme brushes for colors set from code. <c>Application.Current.Resources[key]</c> gives the brush for the
/// Windows theme, which is wrong once the appearance setting forces Light or Dark on the window; this looks the
/// key up in the theme dictionary matching the element's actual theme instead.
/// </summary>
internal static class ThemeBrushes
{
    private static readonly AccessibilitySettings Accessibility = new();

    public static Brush Get(FrameworkElement element, string key) => Get(element.ActualTheme, key);

    public static Brush Get(ElementTheme theme, string key)
    {
        var resources = Application.Current.Resources;
        // High contrast overrides the appearance setting; the app-level lookup already gives its colors.
        if (!Accessibility.HighContrast && theme != ElementTheme.Default
            && Find(resources, key, theme == ElementTheme.Dark ? "Dark" : "Light") is Brush brush)
        {
            return brush;
        }
        return (Brush)resources[key];
    }

    private static object? Find(ResourceDictionary dictionary, string key, string theme)
    {
        // WinUI's dark resources are keyed "Default".
        if ((dictionary.ThemeDictionaries.TryGetValue(theme, out var themed)
                || (theme == "Dark" && dictionary.ThemeDictionaries.TryGetValue("Default", out themed)))
            && themed is ResourceDictionary themeDictionary
            && (themeDictionary.TryGetValue(key, out var value) || (value = Find(themeDictionary, key, theme)) is not null))
        {
            return value;
        }
        for (var i = dictionary.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            if (Find(dictionary.MergedDictionaries[i], key, theme) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
