using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;
using TextMateSharp.Themes;

namespace mqttMultimeter.Controls;

internal static class TextMateEditorHelper
{
    public const double MinFontSize = 8.0;
    public const double MaxFontSize = 32.0;
    public const double FontSizeStep = 0.5;

    static RegistryOptions? _sharedRegistryOptions;
    static IRawTheme? _darkTheme;
    static IRawTheme? _lightTheme;

    public static RegistryOptions SharedRegistryOptions =>
        _sharedRegistryOptions ??= new RegistryOptions(ThemeName.DarkPlus);

    public static TextMate.Installation Install(TextEditor editor, string? scopeName = null)
    {
        ArgumentNullException.ThrowIfNull(editor);

        var installation = editor.InstallTextMate(SharedRegistryOptions);
        if (!string.IsNullOrEmpty(scopeName))
        {
            installation.SetGrammar(scopeName);
        }

        return installation;
    }

    public static void ApplyTheme(TextMate.Installation? installation, ThemeVariant? themeVariant)
    {
        if (installation is null)
        {
            return;
        }

        var theme = themeVariant == ThemeVariant.Light
            ? (_lightTheme ??= SharedRegistryOptions.LoadTheme(ThemeName.LightPlus))
            : (_darkTheme ??= SharedRegistryOptions.LoadTheme(ThemeName.DarkPlus));

        installation.SetTheme(theme);
    }

    public static void AdjustFontSize(TextEditor? editor, double delta)
    {
        if (editor is null)
        {
            return;
        }

        editor.FontSize = Math.Clamp(editor.FontSize + delta, MinFontSize, MaxFontSize);
    }
}
