using System.Collections.ObjectModel;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using mqttMultimeter.Services.Scripting;
using MQTTnet;

namespace mqttMultimeter.Controls;

public sealed class BufferInspectorView : TemplatedControl
{
    public static readonly StyledProperty<byte[]?> BufferProperty = AvaloniaProperty.Register<BufferInspectorView, byte[]?>(nameof(Buffer));

    public static readonly StyledProperty<MqttApplicationMessage?> MessageProperty = AvaloniaProperty.Register<BufferInspectorView, MqttApplicationMessage?>(nameof(Message));

    public static readonly StyledProperty<BufferConverter?> SelectedFormatProperty = AvaloniaProperty.Register<BufferInspectorView, BufferConverter?>(nameof(SelectedFormat));

    public static readonly StyledProperty<IList<BufferConverter>> FormatsProperty = AvaloniaProperty.Register<BufferInspectorView, IList<BufferConverter>>(nameof(Formats));

    public static readonly StyledProperty<bool> ShowRawProperty = AvaloniaProperty.Register<BufferInspectorView, bool>(nameof(ShowRaw));

    public static readonly StyledProperty<bool> ShowTextProperty = AvaloniaProperty.Register<BufferInspectorView, bool>(nameof(ShowText));

    public static readonly StyledProperty<bool> ShowPictureProperty = AvaloniaProperty.Register<BufferInspectorView, bool>(nameof(ShowPicture));

    public static readonly StyledProperty<bool> UseBase64PreDecodingProperty = AvaloniaProperty.Register<BufferInspectorView, bool>(nameof(UseBase64PreDecoding));

    public static readonly StyledProperty<string?> SelectedFormatNameProperty = AvaloniaProperty.Register<BufferInspectorView, string?>(nameof(SelectedFormatName), "Auto");

    public static readonly StyledProperty<string?> DetectedFormatNameProperty = AvaloniaProperty.Register<BufferInspectorView, string?>(nameof(DetectedFormatName));

    public static readonly StyledProperty<bool> ShowDetectedFormatBadgeProperty = AvaloniaProperty.Register<BufferInspectorView, bool>(nameof(ShowDetectedFormatBadge));

    readonly ObservableCollection<BufferConverter> _availableConverters = [];

    Button? _copyToClipboardButton;
    HexBox? _hexBox;
    Viewbox? _pictureBox;
    Button? _saveToFileButton;
    TextEditor? _textEditor;
    TextMate.Installation? _textMateInstallation;

    public BufferInspectorView()
    {
        Formats = _availableConverters;
        RebuildFormats();
        SelectFormat();
    }

    public byte[]? Buffer
    {
        get => GetValue(BufferProperty);
        set => SetValue(BufferProperty, value);
    }

    public MqttApplicationMessage? Message
    {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public IList<BufferConverter> Formats
    {
        get => GetValue(FormatsProperty);
        set => SetValue(FormatsProperty, value);
    }

    public BufferConverter? SelectedFormat
    {
        get => GetValue(SelectedFormatProperty);
        set => SetValue(SelectedFormatProperty, value);
    }

    public string? SelectedFormatName
    {
        get => GetValue(SelectedFormatNameProperty);
        set => SetValue(SelectedFormatNameProperty, value);
    }

    public string? DetectedFormatName
    {
        get => GetValue(DetectedFormatNameProperty);
        private set => SetValue(DetectedFormatNameProperty, value);
    }

    public bool ShowDetectedFormatBadge
    {
        get => GetValue(ShowDetectedFormatBadgeProperty);
        private set => SetValue(ShowDetectedFormatBadgeProperty, value);
    }

    public bool ShowPicture
    {
        get => GetValue(ShowPictureProperty);
        set => SetValue(ShowPictureProperty, value);
    }

    public bool ShowRaw
    {
        get => GetValue(ShowRawProperty);
        set => SetValue(ShowRawProperty, value);
    }

    public bool ShowText
    {
        get => GetValue(ShowTextProperty);
        set => SetValue(ShowTextProperty, value);
    }

    public bool UseBase64PreDecoding
    {
        get => GetValue(UseBase64PreDecodingProperty);
        set => SetValue(UseBase64PreDecodingProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_copyToClipboardButton is not null)
        {
            _copyToClipboardButton.Click -= OnCopyToClipboard;
        }

        if (_saveToFileButton is not null)
        {
            _saveToFileButton.Click -= OnSaveToFile;
        }

        _hexBox = e.NameScope.Get<HexBox>("HexBox");
        _pictureBox = e.NameScope.Get<Viewbox>("PictureBox");

        _textEditor = e.NameScope.Get<TextEditor>("TextEditor");
        _textMateInstallation = TextMateEditorHelper.Install(_textEditor);
        SyncTheme();

        _copyToClipboardButton = e.NameScope.Get<Button>("CopyToClipboardButton");
        _copyToClipboardButton.Click += OnCopyToClipboard;

        _saveToFileButton = e.NameScope.Get<Button>("SaveToFileButton");
        _saveToFileButton.Click += OnSaveToFile;

        Sync();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        if (ScriptHookService.Current is not null)
        {
            ScriptHookService.Current.HooksChanged += OnScriptHooksChanged;
        }

        RebuildFormats();
        SyncTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        if (ScriptHookService.Current is not null)
        {
            ScriptHookService.Current.HooksChanged -= OnScriptHooksChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    void OnScriptHooksChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RebuildFormats();
            Sync();
        });
    }

    void RebuildFormats()
    {
        var previousName = SelectedFormat?.Name ?? SelectedFormatName;
        var previousScriptId = SelectedFormat?.ScriptDecoderId;

        _availableConverters.Clear();
        foreach (var builtIn in BuiltInBufferConverters.All)
        {
            _availableConverters.Add(builtIn);
        }

        var decoders = ScriptHookService.Current?.GetEnabledHooks(ScriptHookType.PayloadDecoder);
        if (decoders is not null)
        {
            foreach (var decoder in decoders)
            {
                var decoderId = decoder.Id;
                _availableConverters.Add(new BufferConverter(
                    $"Script: {decoder.Name}",
                    null,
                    b => ScriptHookService.Current?.DecodeWithScript(decoderId, b, Message).FormattedText ?? string.Empty,
                    decoderId));
            }
        }

        if (previousScriptId.HasValue)
        {
            SelectedFormat = _availableConverters.FirstOrDefault(c => c.ScriptDecoderId == previousScriptId.Value)
                ?? _availableConverters.FirstOrDefault(c => string.Equals(c.Name, "Auto", StringComparison.Ordinal));
        }
        else if (!string.IsNullOrEmpty(previousName))
        {
            SelectedFormat = _availableConverters.FirstOrDefault(c => string.Equals(c.Name, previousName, StringComparison.Ordinal))
                ?? _availableConverters.FirstOrDefault(c => string.Equals(c.Name, "Auto", StringComparison.Ordinal));
        }
    }

    void OnActualThemeVariantChanged(object? sender, EventArgs e) => SyncTheme();

    void SyncTheme() => TextMateEditorHelper.ApplyTheme(_textMateInstallation, ActualThemeVariant);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == UseBase64PreDecodingProperty ||
            change.Property == SelectedFormatProperty ||
            change.Property == BufferProperty ||
            change.Property == MessageProperty)
        {
            Sync();
        }

        if (change.Property == SelectedFormatNameProperty)
        {
            SelectFormat();
        }
    }

    void OnCopyToClipboard(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_textEditor?.Text))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            _ = clipboard?.SetTextAsync(_textEditor.Text);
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

                var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    FileTypeChoices =
                    [
                        new("Binary files")
                        {
                            Patterns = ["*.bin"]
                        }
                    ]
                });

                if (file is null)
                {
                    return;
                }

                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync(Buffer ?? []);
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

    void SelectFormat()
    {
        SelectedFormat = string.IsNullOrEmpty(SelectedFormatName)
            ? Formats.FirstOrDefault(i => string.Equals(i.Name, "Auto", StringComparison.Ordinal))
            : Formats.FirstOrDefault(f => string.Equals(f.Name, SelectedFormatName, StringComparison.Ordinal));

        SelectedFormat ??= Formats.FirstOrDefault();
    }

    void Sync()
    {
        if (SelectedFormat is null)
        {
            return;
        }

        var buffer = Buffer ?? [];
        if (UseBase64PreDecoding)
        {
            try
            {
                buffer = Convert.FromBase64String(Encoding.ASCII.GetString(buffer));
            }
            catch
            {
                // Proceed with raw buffer if Base64 pre-decoding does not apply.
            }
        }

        var effectiveFormat = SelectedFormat;
        ScriptDecodeResult? autoScriptResult = null;
        if (string.Equals(SelectedFormat.Name, "Auto", StringComparison.Ordinal))
        {
            var autoDecoded = ScriptHookService.Current?.TryAutoDecodePayload(buffer, Message);
            if (autoDecoded is { } match)
            {
                autoScriptResult = match.Result;
                DetectedFormatName = $"Script: {match.Decoder.Name}";
                ShowDetectedFormatBadge = buffer.Length > 0;
            }
            else
            {
                var detectedName = BufferFormatDetector.DetectBestFormat(buffer);
                DetectedFormatName = detectedName;
                ShowDetectedFormatBadge = buffer.Length > 0;
                effectiveFormat = Formats.FirstOrDefault(f => string.Equals(f.Name, detectedName, StringComparison.Ordinal))
                    ?? Formats.FirstOrDefault(f => string.Equals(f.Name, "UTF-8", StringComparison.Ordinal))
                    ?? SelectedFormat;
            }
        }
        else
        {
            DetectedFormatName = null;
            ShowDetectedFormatBadge = false;
        }

        var isRaw = string.Equals(effectiveFormat.Name, "RAW", StringComparison.Ordinal);
        var isPicture = !isRaw && string.Equals(effectiveFormat.Name, "Picture", StringComparison.Ordinal);
        ShowRaw = isRaw;
        ShowPicture = isPicture;
        ShowText = !isRaw && !isPicture;

        if (_textEditor is null || _hexBox is null || _pictureBox is null)
        {
            return;
        }

        if (isRaw)
        {
            _hexBox.Value = buffer;
        }
        else if (isPicture)
        {
            if (_pictureBox.Child is Image { Source: Bitmap existingBitmap })
            {
                _pictureBox.Child = null;
                existingBitmap.Dispose();
            }

            try
            {
                using var stream = new MemoryStream(buffer);
                _pictureBox.Child = new Image
                {
                    Source = new Bitmap(stream)
                };
            }
            catch
            {
                _pictureBox.Child = null;
            }
        }
        else
        {
            string text;
            var grammar = effectiveFormat.Grammar;

            if (autoScriptResult is not null)
            {
                text = autoScriptResult.FormattedText ?? string.Empty;
                grammar = autoScriptResult.IsJson ? "source.json.comments" : null;
            }
            else if (effectiveFormat.ScriptDecoderId is { } explicitScriptId)
            {
                var decodeRes = ScriptHookService.Current?.DecodeWithScript(explicitScriptId, buffer, Message);
                if (decodeRes is null)
                {
                    text = string.Empty;
                }
                else if (!decodeRes.IsSuccess)
                {
                    text = decodeRes.ErrorMessage ?? "Script decoder failed.";
                    grammar = null;
                }
                else
                {
                    text = decodeRes.FormattedText ?? string.Empty;
                    grammar = decodeRes.IsJson ? "source.json.comments" : null;
                }
            }
            else
            {
                try
                {
                    text = effectiveFormat.Convert(buffer);
                }
                catch (Exception exception)
                {
                    text = exception.ToString();
                }
            }

            _textMateInstallation?.SetGrammar(grammar);
            _textEditor.Text = text;
        }
    }
}
