using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace mqttMultimeter.Controls;

public sealed class HexBox : TemplatedControl
{
    public static readonly StyledProperty<byte[]?> ValueProperty = AvaloniaProperty.Register<HexBox, byte[]?>(nameof(Value));

    public static readonly StyledProperty<string?> PreviewProperty = AvaloniaProperty.Register<HexBox, string?>(nameof(Preview));

    public static readonly StyledProperty<int> CaretIndexProperty = AvaloniaProperty.Register<HexBox, int>(nameof(CaretIndex));

    TextBox? _contentTextBox;
    INameScope? _templateNameScope;


    public int CaretIndex
    {
        get => GetValue(CaretIndexProperty);
        set => SetValue(CaretIndexProperty, value);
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

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _templateNameScope = e.NameScope;
        _contentTextBox = e.NameScope.Get<TextBox>("PART_ContentTextBox");

        Dump();
        UpdateValues();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty)
        {
            Dump();
        }

        if (change.Property == CaretIndexProperty)
        {
            UpdateValues();
        }
    }

    void Dump()
    {
        if (_contentTextBox == null)
        {
            return;
        }

        var buffer = Value ?? [];

        var column = 0;
        var contentBuilder = new StringBuilder(buffer.Length * 3);
        var previewBuilder = new StringBuilder();

        var isFirst = true;
        for (var i = 0; i < buffer.Length; i++)
        {
            var @byte = buffer[i];

            if (!isFirst)
            {
                contentBuilder.Append(' ');
            }

            contentBuilder.Append($"{@byte:X2}");

            if (@byte is > 0x0020 and < 0x007F)
            {
                previewBuilder.Append((char)@byte);
            }
            else
            {
                previewBuilder.Append('.');
            }

            previewBuilder.Append(' ');

            column++;

            isFirst = false;

            if (column == 16)
            {
                contentBuilder.AppendLine();
                column = 0;

                previewBuilder.AppendLine();

                isFirst = true;
            }
        }

        _contentTextBox.Text = contentBuilder.ToString();
        Preview = previewBuilder.ToString();

        UpdateValues();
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

    void UpdateValues()
    {
        var lineBreaks = (_contentTextBox?.Text is { } text
            ? text.AsSpan(0, CaretIndex)
            : ReadOnlySpan<char>.Empty).Count(Environment.NewLine);

        var offset = (CaretIndex - lineBreaks) / 3;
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