using System.Collections.ObjectModel;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using MessagePack;
using mqttMultimeter.Services.Data;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Text;
using MQTTnet;
using TextMateSharp.Grammars;

namespace mqttMultimeter.Controls;

public sealed class BufferInspectorView : TemplatedControl
{
    static readonly JsonSerializerOptions JsonSerializerOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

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

    readonly RegistryOptions _textEditorRegistryOptions = new(ThemeName.Dark);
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

    readonly ObservableCollection<BufferConverter> _availableConverters = [];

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

    static ObservableCollection<BufferConverter> SharedConverters { get; } =
    [
        new BufferConverter("Auto", null, _ => string.Empty), // Special case!
        new BufferConverter("ASCII", null, b => Encoding.ASCII.GetString(b)),
        new BufferConverter("Base64", null, Convert.ToBase64String),
        new BufferConverter("Binary", null, BinaryEncoder.GetString),
        new BufferConverter("HEX", null, HexEncoder.GetString),
        new BufferConverter("JSON",
            "source.json.comments",
            b => JsonSerializer.Serialize(JsonNode.Parse(b.AsSpan()), JsonSerializerOptions)),


        new BufferConverter("MessagePack as JSON",
            "source.json.comments",
            b =>
            {
                var json = MessagePackSerializer.ConvertToJson(b);
                return JsonSerializerService.Instance?.Format(json) ?? string.Empty;
            }),

        new BufferConverter("Picture", null, _ => "PICTURE"), // Special case!
        new BufferConverter("RAW", null, _ => "RAW"), // Special case!

        new BufferConverter("Sparkplug B",
            "source.json.comments",
            b =>
            {
                var payload = Org.Eclipse.Tahu.Protobuf.Payload.Parser.ParseFrom(b);
                return JsonSerializer.Serialize(payload, JsonSerializerOptions);
            }),

        new BufferConverter("Unicode", null, b => Encoding.Unicode.GetString(b)),
        new BufferConverter("UTF-8", null, b => Encoding.UTF8.GetString(b)),
        new BufferConverter("UTF-32", null, b => Encoding.UTF32.GetString(b)),
        new BufferConverter("XML",
            "text.xml",
            b =>
            {
                var xml = Encoding.UTF8.GetString(b);
                return XDocument.Parse(xml).ToString(SaveOptions.None);
            })
    ];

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
        _textMateInstallation = _textEditor.InstallTextMate(_textEditorRegistryOptions);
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
        foreach (var builtIn in SharedConverters)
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

    void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        SyncTheme();
    }

    void SyncTheme()
    {
        if (_textMateInstallation == null)
        {
            return;
        }

        var themeName = ActualThemeVariant == ThemeVariant.Light ? ThemeName.LightPlus : ThemeName.DarkPlus;
        _textMateInstallation.SetTheme(_textEditorRegistryOptions.LoadTheme(themeName));
    }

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
        if (!string.IsNullOrEmpty(_textEditor!.Text))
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
                var filePickerOptions = new FilePickerSaveOptions
                {
                    FileTypeChoices =
                    [
                        new("Binary files")
                        {
                            Patterns = ["*.bin"]
                        }
                    ]
                };

                var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(filePickerOptions);
                if (file == null)
                {
                    return;
                }

                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync(Buffer ?? []);
            }
            catch (FileNotFoundException)
            {
                // Ignore this case!
            }
            catch (Exception exception)
            {
                App.ShowException(exception);
            }
        });
    }

    void SelectFormat()
    {
        if (string.IsNullOrEmpty(SelectedFormatName))
        {
            SelectedFormat = Formats.FirstOrDefault(i => i.Name.Equals("Auto"));
        }
        else
        {
            SelectedFormat = Formats.FirstOrDefault(f => string.Equals(f.Name, SelectedFormatName));
        }

        if (SelectedFormat == null)
        {
            SelectedFormat = Formats.FirstOrDefault();
        }
    }

    void Sync()
    {
        if (SelectedFormat == null)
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
                // Go ahead if decoding did not work. It is probably not required.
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

        if (string.Equals(effectiveFormat.Name, "RAW", StringComparison.Ordinal))
        {
            ShowRaw = true;
            ShowText = false;
            ShowPicture = false;
        }
        else if (string.Equals(effectiveFormat.Name, "Picture", StringComparison.Ordinal))
        {
            ShowPicture = true;
            ShowText = false;
            ShowRaw = false;
        }
        else
        {
            ShowText = true;
            ShowPicture = false;
            ShowRaw = false;
        }

        if (_textEditor == null || _hexBox == null || _pictureBox == null)
        {
            return;
        }

        if (string.Equals(effectiveFormat.Name, "RAW", StringComparison.Ordinal))
        {
            // Only fill the data of the hex box when it is actually used!
            _hexBox.Value = buffer;
        }
        else if (string.Equals(effectiveFormat.Name, "Picture", StringComparison.Ordinal))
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
                // Ignore. We may can set a picture here indicating that the format is not supported.
                _pictureBox.Child = null;
            }
        }
        else
        {
            string text;
            string? grammar = effectiveFormat.Grammar;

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

            // It is important to set the content after the grammar so that
            // the highlighting gets applied properly!
            _textEditor.Text = text;
        }
    }
}