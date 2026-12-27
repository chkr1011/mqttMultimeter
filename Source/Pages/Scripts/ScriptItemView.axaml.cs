using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.TextMate;
using mqttMultimeter.Pages.Scripts.Completion;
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
    CompletionWindow? _completionWindow;
    GridLength _lastReferenceColumnWidth = new(1.1, GridUnitType.Star);
    bool _isSyncingText;

    public ScriptItemView()
    {
        InitializeComponent();

        _textMateInstallation = PART_CodeEditor.InstallTextMate(_registryOptions);
        _textMateInstallation.SetGrammar("source.js");
        PART_CodeEditor.TextChanged += OnEditorTextChanged;
        PART_CodeEditor.TextArea.TextEntering += OnTextAreaTextEntering;
        PART_CodeEditor.TextArea.TextEntered += OnTextAreaTextEntered;
        PART_CodeEditor.TextArea.AddHandler(KeyDownEvent, OnTextAreaPreviewKeyDown, RoutingStrategies.Tunnel);

        CopyCodeButton.Click += OnCopyCodeClicked;
        LoadCodeButton.Click += OnLoadCodeClicked;
        SaveCodeButton.Click += OnSaveCodeClicked;
        TriggerIntelliSenseButton.Click += OnTriggerIntelliSenseClicked;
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
        CloseCompletionWindow();
        DetachViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        CloseCompletionWindow();
        DetachViewModel();

        if (DataContext is ScriptItemViewModel vm)
        {
            _boundViewModel = vm;
            _boundViewModel.PropertyChanged += OnViewModelPropertyChanged;
            _boundViewModel.InsertSnippetRequested += OnInsertSnippetRequested;
            SyncEditorFromViewModel(vm.Code);
            SyncReferenceColumnVisibility(vm.IsReferenceVisible);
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
            _boundViewModel.InsertSnippetRequested -= OnInsertSnippetRequested;
            _boundViewModel = null;
        }
    }

    void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        if (e.PropertyName == nameof(ScriptItemViewModel.Code) && !_isSyncingText)
        {
            SyncEditorFromViewModel(_boundViewModel.Code);
        }
        else if (e.PropertyName == nameof(ScriptItemViewModel.IsReferenceVisible))
        {
            SyncReferenceColumnVisibility(_boundViewModel.IsReferenceVisible);
        }
    }

    void SyncReferenceColumnVisibility(bool isVisible)
    {
        if (PART_EditorAndReferenceGrid.ColumnDefinitions.Count < 3)
        {
            return;
        }

        var refColumn = PART_EditorAndReferenceGrid.ColumnDefinitions[2];
        if (isVisible)
        {
            if (refColumn.Width.Value <= 0)
            {
                refColumn.Width = _lastReferenceColumnWidth.Value > 0
                    ? _lastReferenceColumnWidth
                    : new GridLength(1.1, GridUnitType.Star);
            }
        }
        else
        {
            if (refColumn.Width.Value > 0)
            {
                _lastReferenceColumnWidth = refColumn.Width;
            }

            refColumn.Width = new GridLength(0);
        }
    }

    void OnInsertSnippetRequested(string snippet)
    {
        if (string.IsNullOrEmpty(snippet))
        {
            return;
        }

        CloseCompletionWindow();

        var doc = PART_CodeEditor.Document;
        var selectionLength = PART_CodeEditor.SelectionLength;
        var offset = selectionLength > 0 ? PART_CodeEditor.SelectionStart : PART_CodeEditor.CaretOffset;
        offset = Math.Clamp(offset, 0, doc.TextLength);

        var textToInsert = snippet;
        if (selectionLength == 0 && offset > 0)
        {
            var prevChar = doc.GetCharAt(offset - 1);
            if (!char.IsWhiteSpace(prevChar) && prevChar is not '(' and not '[' and not '{')
            {
                textToInsert = Environment.NewLine + snippet;
            }
        }

        doc.Replace(offset, selectionLength, textToInsert);
        PART_CodeEditor.CaretOffset = Math.Clamp(offset + textToInsert.Length, 0, doc.TextLength);
        PART_CodeEditor.Focus();
    }

    void OnTriggerIntelliSenseClicked(object? sender, RoutedEventArgs e)
    {
        PART_CodeEditor.Focus();
        ShowOrUpdateCompletionWindow(explicitTrigger: true);
    }

    void OnTextAreaPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            ShowOrUpdateCompletionWindow(explicitTrigger: true);
        }
    }

    void OnTextAreaTextEntering(object? sender, TextInputEventArgs e)
    {
        if (_completionWindow is null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        var ch = e.Text[0];
        if (ch is ';' or ')' or ',' or '\n' or '\r')
        {
            CloseCompletionWindow();
        }
    }

    void OnTextAreaTextEntered(object? sender, TextInputEventArgs e)
    {
        if (_boundViewModel is null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        var ch = e.Text[0];
        if (ch is '.' or '"' or '\'' or '(')
        {
            ShowOrUpdateCompletionWindow(explicitTrigger: true);
        }
        else if (char.IsLetterOrDigit(ch) || ch is '_' or '$' || (_completionWindow is not null && ch == ' '))
        {
            ShowOrUpdateCompletionWindow(explicitTrigger: _completionWindow is not null);
        }
        else if (_completionWindow is not null)
        {
            CloseCompletionWindow();
        }
    }

    void ShowOrUpdateCompletionWindow(bool explicitTrigger)
    {
        if (_boundViewModel is null)
        {
            return;
        }

        var docText = PART_CodeEditor.Text ?? string.Empty;
        var caretOffset = Math.Clamp(PART_CodeEditor.CaretOffset, 0, docText.Length);
        var context = _boundViewModel.OwnerPage.GetCompletionContext();

        var result = JavaScriptCompletionProvider.GetCompletions(
            docText,
            caretOffset,
            _boundViewModel.HookType,
            context,
            explicitTrigger);

        if (!result.HasItems)
        {
            CloseCompletionWindow();
            return;
        }

        CloseCompletionWindow();

        _completionWindow = new CompletionWindow(PART_CodeEditor.TextArea)
        {
            StartOffset = result.ReplaceStartOffset,
            EndOffset = result.ReplaceStartOffset + result.ReplaceLength,
            Width = 310,
            MaxHeight = 260
        };

        var data = _completionWindow.CompletionList.CompletionData;
        foreach (var item in result.Items)
        {
            data.Add(new AvaloniaScriptCompletionData(item));
        }

        if (_completionWindow.CompletionList.ListBox.ItemCount > 0)
        {
            _completionWindow.CompletionList.SelectedItem = data[0];
        }

        _completionWindow.Closed += (_, _) => _completionWindow = null;
        _completionWindow.Show();
    }

    void CloseCompletionWindow()
    {
        if (_completionWindow is not null)
        {
            var win = _completionWindow;
            _completionWindow = null;
            win.Close();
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
