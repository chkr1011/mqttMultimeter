using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace mqttMultimeter.Controls;

public sealed class HexBox : TemplatedControl
{
    public const int BytesPerRow = 16;
    const int HexRowStride = BytesPerRow * 3; // 47 hex chars + 1 '\n'
    const int PreviewRowStride = BytesPerRow + 1; // 16 ASCII chars + 1 '\n'

    public static readonly StyledProperty<byte[]?> ValueProperty = AvaloniaProperty.Register<HexBox, byte[]?>(nameof(Value));

    public static readonly StyledProperty<string?> OffsetsProperty = AvaloniaProperty.Register<HexBox, string?>(nameof(Offsets));

    public static readonly StyledProperty<string?> PreviewProperty = AvaloniaProperty.Register<HexBox, string?>(nameof(Preview));

    public static readonly StyledProperty<int> CaretIndexProperty = AvaloniaProperty.Register<HexBox, int>(nameof(CaretIndex));

    public static readonly StyledProperty<int> HexSelectionStartProperty = AvaloniaProperty.Register<HexBox, int>(nameof(HexSelectionStart));

    public static readonly StyledProperty<int> HexSelectionEndProperty = AvaloniaProperty.Register<HexBox, int>(nameof(HexSelectionEnd));

    public static readonly StyledProperty<int> PreviewCaretIndexProperty = AvaloniaProperty.Register<HexBox, int>(nameof(PreviewCaretIndex));

    public static readonly StyledProperty<int> PreviewSelectionStartProperty = AvaloniaProperty.Register<HexBox, int>(nameof(PreviewSelectionStart));

    public static readonly StyledProperty<int> PreviewSelectionEndProperty = AvaloniaProperty.Register<HexBox, int>(nameof(PreviewSelectionEnd));

    TextBox? _contentTextBox;
    INameScope? _templateNameScope;
    bool _isSyncingCursor;

    public int CaretIndex
    {
        get => GetValue(CaretIndexProperty);
        set => SetValue(CaretIndexProperty, value);
    }

    public int HexSelectionStart
    {
        get => GetValue(HexSelectionStartProperty);
        set => SetValue(HexSelectionStartProperty, value);
    }

    public int HexSelectionEnd
    {
        get => GetValue(HexSelectionEndProperty);
        set => SetValue(HexSelectionEndProperty, value);
    }

    public int PreviewCaretIndex
    {
        get => GetValue(PreviewCaretIndexProperty);
        set => SetValue(PreviewCaretIndexProperty, value);
    }

    public int PreviewSelectionStart
    {
        get => GetValue(PreviewSelectionStartProperty);
        set => SetValue(PreviewSelectionStartProperty, value);
    }

    public int PreviewSelectionEnd
    {
        get => GetValue(PreviewSelectionEndProperty);
        set => SetValue(PreviewSelectionEndProperty, value);
    }

    public string? Offsets
    {
        get => GetValue(OffsetsProperty);
        set => SetValue(OffsetsProperty, value);
    }

    public string? Preview
    {
        get => GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public byte[]? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static int HexCaretToByteOffset(int hexCaretIndex, int bufferLength)
    {
        if (bufferLength <= 0 || hexCaretIndex <= 0)
        {
            return 0;
        }

        var row = hexCaretIndex / HexRowStride;
        var col = Math.Min(BytesPerRow - 1, (hexCaretIndex % HexRowStride) / 3);
        var offset = row * BytesPerRow + col;
        return Math.Clamp(offset, 0, bufferLength - 1);
    }

    public static int PreviewCaretToByteOffset(int previewCaretIndex, int bufferLength)
    {
        if (bufferLength <= 0 || previewCaretIndex <= 0)
        {
            return 0;
        }

        var row = previewCaretIndex / PreviewRowStride;
        var col = Math.Min(BytesPerRow - 1, previewCaretIndex % PreviewRowStride);
        var offset = row * BytesPerRow + col;
        return Math.Clamp(offset, 0, bufferLength - 1);
    }

    public static int ByteOffsetToHexCaret(int byteOffset)
    {
        if (byteOffset <= 0)
        {
            return 0;
        }

        var row = byteOffset / BytesPerRow;
        var col = byteOffset % BytesPerRow;
        return row * HexRowStride + col * 3;
    }

    public static int ByteOffsetToPreviewCaret(int byteOffset)
    {
        if (byteOffset <= 0)
        {
            return 0;
        }

        var row = byteOffset / BytesPerRow;
        var col = byteOffset % BytesPerRow;
        return row * PreviewRowStride + col;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _templateNameScope = e.NameScope;
        _contentTextBox = e.NameScope.Get<TextBox>("PART_ContentTextBox");

        Dump();
        SyncFromHexCaret();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty)
        {
            Dump();
            SyncFromHexCaret();
        }
        else if (change.Property == CaretIndexProperty && !_isSyncingCursor)
        {
            SyncFromHexCaret();
        }
        else if (change.Property == PreviewCaretIndexProperty && !_isSyncingCursor)
        {
            SyncFromPreviewCaret();
        }
    }

    void Dump()
    {
        if (_contentTextBox == null)
        {
            return;
        }

        var buffer = Value ?? [];

        var rowCount = (buffer.Length + BytesPerRow - 1) / BytesPerRow;
        var offsetBuilder = new StringBuilder(rowCount * 9);
        var contentBuilder = new StringBuilder(buffer.Length * 3);
        var previewBuilder = new StringBuilder(buffer.Length + rowCount);

        for (var i = 0; i < buffer.Length; i++)
        {
            var col = i % BytesPerRow;
            if (col == 0)
            {
                if (i > 0)
                {
                    offsetBuilder.Append('\n');
                    contentBuilder.Append('\n');
                    previewBuilder.Append('\n');
                }

                offsetBuilder.Append($"{i:X8}");
            }
            else
            {
                contentBuilder.Append(' ');
            }

            var @byte = buffer[i];
            contentBuilder.Append($"{@byte:X2}");
            previewBuilder.Append(@byte is >= 0x20 and < 0x7F ? (char)@byte : '.');
        }

        _isSyncingCursor = true;
        try
        {
            Offsets = offsetBuilder.ToString();
            _contentTextBox.Text = contentBuilder.ToString();
            Preview = previewBuilder.ToString();
            CaretIndex = 0;
            PreviewCaretIndex = 0;
            HexSelectionStart = 0;
            HexSelectionEnd = 0;
            PreviewSelectionStart = 0;
            PreviewSelectionEnd = buffer.Length > 0 ? 1 : 0;
        }
        finally
        {
            _isSyncingCursor = false;
        }
    }

    void SyncFromHexCaret()
    {
        var length = Value?.Length ?? 0;
        var offset = HexCaretToByteOffset(CaretIndex, length);

        _isSyncingCursor = true;
        try
        {
            if (length > 0)
            {
                var previewIndex = ByteOffsetToPreviewCaret(offset);
                PreviewCaretIndex = previewIndex;
                PreviewSelectionStart = previewIndex;
                PreviewSelectionEnd = previewIndex + 1;
            }
            else
            {
                PreviewCaretIndex = 0;
                PreviewSelectionStart = 0;
                PreviewSelectionEnd = 0;
            }
        }
        finally
        {
            _isSyncingCursor = false;
        }

        UpdateValues(offset);
    }

    void SyncFromPreviewCaret()
    {
        var length = Value?.Length ?? 0;
        var offset = PreviewCaretToByteOffset(PreviewCaretIndex, length);

        _isSyncingCursor = true;
        try
        {
            if (length > 0)
            {
                var hexIndex = ByteOffsetToHexCaret(offset);
                CaretIndex = hexIndex;
                HexSelectionStart = hexIndex;
                HexSelectionEnd = hexIndex + 2;

                var previewIndex = ByteOffsetToPreviewCaret(offset);
                PreviewSelectionStart = previewIndex;
                PreviewSelectionEnd = previewIndex + 1;
            }
            else
            {
                CaretIndex = 0;
                HexSelectionStart = 0;
                HexSelectionEnd = 0;
                PreviewSelectionStart = 0;
                PreviewSelectionEnd = 0;
            }
        }
        finally
        {
            _isSyncingCursor = false;
        }

        UpdateValues(offset);
    }

    static string GetBits(byte @byte)
    {
        return string.Create(9, @byte, static (span, value) =>
        {
            var pos = 0;
            for (var i = 7; i >= 0; i--)
            {
                span[pos++] = (value & (1 << i)) > 0 ? '1' : '0';
                if (i == 4)
                {
                    span[pos++] = '.';
                }
            }
        });
    }

    delegate string SpanValueProvider(ReadOnlySpan<byte> buffer);

    void SetValue(string textBoxName, ReadOnlySpan<byte> buffer, int bufferMinLength, SpanValueProvider valueProvider)
    {
        if (_templateNameScope?.Find<TextBox>(textBoxName) is not { } textBox)
        {
            return;
        }

        if (buffer.Length < bufferMinLength)
        {
            textBox.Text = string.Empty;
        }
        else
        {
            textBox.Text = valueProvider(buffer);
        }
    }

    void SetValue(string textBoxName, object value)
    {
        if (_templateNameScope?.Find<TextBox>(textBoxName) is { } textBox)
        {
            textBox.Text = Convert.ToString(value);
        }
    }

    void UpdateValues(int offset)
    {
        var length = Value?.Length ?? 0;
        var remaining = length - offset - 1;
        if (remaining < 0)
        {
            remaining = 0;
        }

        var buffer = Value is not null && offset >= 0 && offset < Value.Length
            ? Value.AsSpan(offset)
            : ReadOnlySpan<byte>.Empty;

        SetValue("Length", length.ToString(CultureInfo.InvariantCulture));
        SetValue("ValueOffset", offset.ToString(CultureInfo.InvariantCulture));
        SetValue("ValueRemaining", remaining.ToString(CultureInfo.InvariantCulture));
        SetValue("ValueHex", buffer, 1, static b => Convert.ToHexString(b[..1]));
        SetValue("Value8Bit", buffer, 1, static b => GetBits(b[0]));
        SetValue("ValueBoolean", buffer, 1, static b => (b[0] > 0).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueInt8", buffer, 1, static b => b[0].ToString(CultureInfo.InvariantCulture));
        SetValue("ValueInt16", buffer, 2, static b => BitConverter.ToInt16(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueUInt16", buffer, 2, static b => BitConverter.ToUInt16(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueInt32", buffer, 4, static b => BitConverter.ToInt32(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueUInt32", buffer, 4, static b => BitConverter.ToUInt32(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueInt64", buffer, 8, static b => BitConverter.ToInt64(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueUInt64", buffer, 8, static b => BitConverter.ToUInt64(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueDouble", buffer, 8, static b => BitConverter.ToDouble(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueFloat", buffer, 4, static b => BitConverter.ToSingle(b).ToString(CultureInfo.InvariantCulture));
        SetValue("ValueAscii", buffer, 1, static b => Encoding.ASCII.GetString(b[..1]));
        SetValue("ValueUTF8", buffer, 2, static b => Encoding.UTF8.GetString(b[..2]));
        SetValue("ValueUTF32", buffer, 4, static b => Encoding.UTF32.GetString(b[..4]));
    }
}
