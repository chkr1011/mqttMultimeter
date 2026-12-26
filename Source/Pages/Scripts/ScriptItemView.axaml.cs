using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptItemView : UserControl
{
    static readonly List<FilePickerFileType> JsFileFilters =
    [
        new("JavaScript files")
        {
            Patterns = ["*.js", "*.mjs"]
        },
        new("All files")
        {
            Patterns = ["*"]
        }
    ];

    readonly RegistryOptions _registryOptions = new(ThemeName.DarkPlus);
    readonly TextMate.Installation _textMateInstallation;

    ScriptItemViewModel? _boundViewModel;
    bool _isSyncingText;

    public ScriptItemView()
    {
        InitializeComponent();

        _textMateInstallation = PART_CodeEditor.InstallTextMate(_registryOptions);
        _textMateInstallation.SetGrammar("source.js");
        PART_CodeEditor.TextChanged += OnEditorTextChanged;

        CopyCodeButton.Click += OnCopyCodeClicked;
        LoadCodeButton.Click += OnLoadCodeClicked;
        SaveCodeButton.Click += OnSaveCodeClicked;
        IncreaseFontButton.Click += OnIncreaseFontClicked;
        DecreaseFontButton.Click += OnDecreaseFontClicked;
        CopyConsoleButton.Click += OnCopyConsoleClicked;

        SyncTheme();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        SyncTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        DetachViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        DetachViewModel();

        if (DataContext is ScriptItemViewModel vm)
        {
            _boundViewModel = vm;
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
            SyncEditorFromViewModel(vm.Code);
        }
        else
        {
            SyncEditorFromViewModel(string.Empty);
        }
    }

    void DetachViewModel()
    {
        if (_boundViewModel is not null)
        {
            _boundViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _boundViewModel = null;
        }
    }

    void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScriptItemViewModel.Code) && !_isSyncingText && _boundViewModel is not null)
        {
            SyncEditorFromViewModel(_boundViewModel.Code);
        }
    }

    void SyncEditorFromViewModel(string code)
    {
        if (string.Equals(PART_CodeEditor.Text, code, StringComparison.Ordinal))
        {
            return;
        }

        _isSyncingText = true;
        try
        {
            PART_CodeEditor.Text = code;
        }
        finally
        {
            _isSyncingText = false;
        }
    }

    void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_isSyncingText || _boundViewModel is null)
        {
            return;
        }

        _isSyncingText = true;
        try
        {
            _boundViewModel.Code = PART_CodeEditor.Text ?? string.Empty;
        }
        finally
        {
            _isSyncingText = false;
        }
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        SyncTheme();
    }

    void SyncTheme()
    {
        var theme = ActualThemeVariant == ThemeVariant.Light ? ThemeName.LightPlus : ThemeName.DarkPlus;
        _textMateInstallation.SetTheme(_registryOptions.LoadTheme(theme));
    }

    void OnIncreaseFontClicked(object? sender, RoutedEventArgs e)
    {
        PART_CodeEditor.FontSize = Math.Min(32, PART_CodeEditor.FontSize + 0.5);
    }

    void OnDecreaseFontClicked(object? sender, RoutedEventArgs e)
    {
        PART_CodeEditor.FontSize = Math.Max(8, PART_CodeEditor.FontSize - 0.5);
    }

    void OnCopyCodeClicked(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(PART_CodeEditor.Text))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(PART_CodeEditor.Text);
        }
    }

    void OnCopyConsoleClicked(object? sender, RoutedEventArgs e)
    {
        if (_boundViewModel is not null && !string.IsNullOrEmpty(_boundViewModel.ConsoleOutput))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(_boundViewModel.ConsoleOutput);
        }
    }

    void OnLoadCodeClicked(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null || _boundViewModel is null)
            {
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load JavaScript File",
                FileTypeFilter = JsFileFilters
            });

            if (files.Count == 0)
            {
                return;
            }

            try
            {
                using var reader = new StreamReader(await files[0].OpenReadAsync());
                _boundViewModel.Code = await reader.ReadToEndAsync();
            }
            catch (FileNotFoundException)
            {
                // Ignore missing file.
            }
            catch (Exception ex)
            {
                App.ShowException(ex);
            }
        });
    }

    void OnSaveCodeClicked(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null || _boundViewModel is null)
            {
                return;
            }

            try
            {
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save JavaScript File",
                    DefaultExtension = ".js",
                    SuggestedFileName = $"{_boundViewModel.Name}.js",
                    FileTypeChoices = JsFileFilters
                });

                if (file is null)
                {
                    return;
                }

                await using var writer = new StreamWriter(await file.OpenWriteAsync());
                await writer.WriteAsync(_boundViewModel.Code);
            }
            catch (FileNotFoundException)
            {
                // Ignore missing file.
            }
            catch (Exception ex)
            {
                App.ShowException(ex);
            }
        });
    }
}
