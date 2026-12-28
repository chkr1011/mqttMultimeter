using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace mqttMultimeter.Controls;

public sealed class BufferEditor : TemplatedControl
{
    static readonly List<FilePickerFileType> FileDialogFilters =
    [
        new("JSON files")
        {
            Patterns = ["*.json"]
        },
        new("Text files")
        {
            Patterns = ["*.txt"]
        },
        new("XML files")
        {
            Patterns = ["*.xml"]
        },
        new("All files")
        {
            Patterns = ["*"]
        }
    ];

    static readonly List<FilePickerFileType> PathFileDialogFilters =
    [
        new("All files")
        {
            Patterns = ["*"]
        },
        new("JSON files")
        {
            Patterns = ["*.json"]
        },
        new("Text files")
        {
            Patterns = ["*.txt"]
        },
        new("XML files")
        {
            Patterns = ["*.xml"]
        }
    ];

    public static readonly StyledProperty<string?> BufferProperty = AvaloniaProperty.Register<BufferEditor, string?>(nameof(Buffer));

    public static readonly StyledProperty<bool> IsTextProperty = AvaloniaProperty.Register<BufferEditor, bool>(nameof(IsText), true);

    public static readonly StyledProperty<bool> IsBase64Property = AvaloniaProperty.Register<BufferEditor, bool>(nameof(IsBase64));

    public static readonly StyledProperty<bool> IsJsonProperty = AvaloniaProperty.Register<BufferEditor, bool>(nameof(IsJson));

    public static readonly StyledProperty<bool> IsXmlProperty = AvaloniaProperty.Register<BufferEditor, bool>(nameof(IsXml));

    public static readonly StyledProperty<bool> IsPathProperty = AvaloniaProperty.Register<BufferEditor, bool>(nameof(IsPath));

    public static readonly StyledProperty<BufferFormat> BufferFormatProperty = AvaloniaProperty.Register<BufferEditor, BufferFormat>(nameof(BufferFormat));

    Button? _copyToClipboardButton;
    Button? _decreaseFontSizeButton;
    Button? _increaseFontSizeButton;
    bool _isUpdatingTextInternally;
    Button? _loadFromFileButton;
    Button? _reformatButton;
    Button? _saveToFileButton;
    TextEditor? _textEditor;
    TextMate.Installation? _textMateInstallation;

    public BufferEditor()
    {
        IsText = true;
    }

    public string? Buffer
    {
        get => GetValue(BufferProperty);
        set => SetValue(BufferProperty, value);
    }

    public BufferFormat BufferFormat
    {
        get => GetValue(BufferFormatProperty);
        set => SetValue(BufferFormatProperty, value);
    }

    public bool IsBase64
    {
        get => GetValue(IsBase64Property);
        set => SetValue(IsBase64Property, value);
    }

    public bool IsJson
    {
        get => GetValue(IsJsonProperty);
        set => SetValue(IsJsonProperty, value);
    }

    public bool IsPath
    {
        get => GetValue(IsPathProperty);
        set => SetValue(IsPathProperty, value);
    }

    public bool IsText
    {
        get => GetValue(IsTextProperty);
        set => SetValue(IsTextProperty, value);
    }

    public bool IsXml
    {
        get => GetValue(IsXmlProperty);
        set => SetValue(IsXmlProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_textEditor is not null)
        {
            _textEditor.TextChanged -= OnTextEditorTextChanged;
        }

        if (_copyToClipboardButton is not null)
        {
            _copyToClipboardButton.Click -= OnCopyToClipboard;
        }

        if (_saveToFileButton is not null)
        {
            _saveToFileButton.Click -= OnSaveToFile;
        }

        if (_loadFromFileButton is not null)
        {
            _loadFromFileButton.Click -= OnLoadFromFile;
        }

        if (_reformatButton is not null)
        {
            _reformatButton.Click -= OnReformat;
        }

        if (_increaseFontSizeButton is not null)
        {
            _increaseFontSizeButton.Click -= OnIncreaseFontSize;
        }

        if (_decreaseFontSizeButton is not null)
        {
            _decreaseFontSizeButton.Click -= OnDecreaseFontSize;
        }

        _textEditor = e.NameScope.Get<TextEditor>("TextEditor");
        _textEditor.TextChanged += OnTextEditorTextChanged;
        _textMateInstallation = TextMateEditorHelper.Install(_textEditor);
        SyncTheme();

        _copyToClipboardButton = e.NameScope.Get<Button>("CopyToClipboardButton");
        _copyToClipboardButton.Click += OnCopyToClipboard;

        _saveToFileButton = e.NameScope.Get<Button>("SaveToFileButton");
        _saveToFileButton.Click += OnSaveToFile;

        _loadFromFileButton = e.NameScope.Get<Button>("LoadFromFileButton");
        _loadFromFileButton.Click += OnLoadFromFile;

        _reformatButton = e.NameScope.Get<Button>("ReformatButton");
        _reformatButton.Click += OnReformat;

        _increaseFontSizeButton = e.NameScope.Get<Button>("IncreaseFontSizeButton");
        _increaseFontSizeButton.Click += OnIncreaseFontSize;

        _decreaseFontSizeButton = e.NameScope.Get<Button>("DecreaseFontSizeButton");
        _decreaseFontSizeButton.Click += OnDecreaseFontSize;

        SyncText();
        SyncGrammar();
        SyncBufferFormat();
    }

    void OnIncreaseFontSize(object? sender, RoutedEventArgs e) =>
        TextMateEditorHelper.AdjustFontSize(_textEditor, TextMateEditorHelper.FontSizeStep);

    void OnDecreaseFontSize(object? sender, RoutedEventArgs e) =>
        TextMateEditorHelper.AdjustFontSize(_textEditor, -TextMateEditorHelper.FontSizeStep);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        SyncTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => SyncTheme();

    void SyncTheme() => TextMateEditorHelper.ApplyTheme(_textMateInstallation, ActualThemeVariant);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == BufferProperty)
        {
            if (!_isUpdatingTextInternally)
            {
                SyncText();
            }
        }
        else if (change.Property == IsTextProperty ||
                 change.Property == IsBase64Property ||
                 change.Property == IsJsonProperty ||
                 change.Property == IsXmlProperty ||
                 change.Property == IsPathProperty)
        {
            if (change.NewValue is true)
            {
                SyncGrammar();
                SyncBufferFormat();
            }
        }
    }

    void OnCopyToClipboard(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(Buffer))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(Buffer);
        }
    }

    internal static IReadOnlyList<FilePickerFileType> GetLoadFileTypeFilters(bool isPath) =>
        isPath ? PathFileDialogFilters : FileDialogFilters;

    internal static async Task<string> ReadLoadedFileBufferAsync(
        IStorageFile file,
        bool isPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (isPath)
        {
            var localPath = file.TryGetLocalPath();
            if (!string.IsNullOrEmpty(localPath))
            {
                return localPath;
            }

            if (file.Path.IsAbsoluteUri && file.Path.IsFile)
            {
                return file.Path.LocalPath;
            }
        }

        using var stream = new StreamReader(await file.OpenReadAsync().ConfigureAwait(false));
        return await stream.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    void OnLoadFromFile(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel is null)
            {
                return;
            }

            var isPath = IsPath;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                FileTypeFilter = GetLoadFileTypeFilters(isPath)
            });

            if (files.Count == 0)
            {
                return;
            }

            try
            {
                Buffer = await ReadLoadedFileBufferAsync(files[0], isPath);
            }
            catch (FileNotFoundException)
            {
                // Ignore missing file.
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
        });
    }

    void OnReformat(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(Buffer))
        {
            return;
        }

        try
        {
            if (IsJson)
            {
                var json = JToken.Parse(Buffer);
                Buffer = json.ToString(Formatting.Indented);
            }
            else if (IsXml)
            {
                var xml = XDocument.Parse(Buffer);
                Buffer = xml.ToString(SaveOptions.None);
            }
        }
        catch
        {
            // Ignore formatting errors when input is not valid JSON/XML.
        }
    }

    void OnSaveToFile(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is null)
                {
                    return;
                }

                var defaultExtension = IsJson ? ".json" : (IsXml ? ".xml" : ".txt");
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    FileTypeChoices = FileDialogFilters,
                    DefaultExtension = defaultExtension
                });

                if (file is null)
                {
                    return;
                }

                await using var stream = new StreamWriter(await file.OpenWriteAsync());
                await stream.WriteAsync(Buffer ?? string.Empty);
            }
            catch (FileNotFoundException)
            {
                // Ignore missing file.
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
        });
    }

    void OnTextEditorTextChanged(object? sender, EventArgs e)
    {
        var text = _textEditor!.Text;

        _isUpdatingTextInternally = true;
        try
        {
            Buffer = text;
        }
        finally
        {
            _isUpdatingTextInternally = false;
        }
    }

    void SyncBufferFormat()
    {
        if (IsText || IsJson || IsXml)
        {
            BufferFormat = BufferFormat.Plain;
        }
        else if (IsBase64)
        {
            BufferFormat = BufferFormat.Base64;
        }
        else if (IsPath)
        {
            BufferFormat = BufferFormat.Path;
        }
    }

    void SyncGrammar()
    {
        if (_textMateInstallation is null)
        {
            return;
        }

        if (IsJson)
        {
            _textMateInstallation.SetGrammar("source.json.comments");
        }
        else if (IsXml)
        {
            _textMateInstallation.SetGrammar("text.xml");
        }
        else
        {
            _textMateInstallation.SetGrammar(null);
        }
    }

    void SyncText()
    {
        if (_textEditor is not null)
        {
            _textEditor.Text = Buffer;
        }
    }
}
