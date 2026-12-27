using Avalonia.Controls;

namespace mqttMultimeter.Controls;

internal sealed class HexDataInspectorFields
{
    TextBox? _length;
    TextBox? _offset;
    TextBox? _remaining;
    TextBox? _hex;
    TextBox? _binary8Bit;
    TextBox? _boolean;
    TextBox? _int8;
    TextBox? _int16;
    TextBox? _uInt16;
    TextBox? _int32;
    TextBox? _uInt32;
    TextBox? _int64;
    TextBox? _uInt64;
    TextBox? _float32;
    TextBox? _float64;
    TextBox? _ascii;
    TextBox? _utf8;
    TextBox? _utf32;

    public void Bind(INameScope nameScope)
    {
        _length = nameScope.Find<TextBox>("Length");
        _offset = nameScope.Find<TextBox>("ValueOffset");
        _remaining = nameScope.Find<TextBox>("ValueRemaining");
        _hex = nameScope.Find<TextBox>("ValueHex");
        _binary8Bit = nameScope.Find<TextBox>("Value8Bit");
        _boolean = nameScope.Find<TextBox>("ValueBoolean");
        _int8 = nameScope.Find<TextBox>("ValueInt8");
        _int16 = nameScope.Find<TextBox>("ValueInt16");
        _uInt16 = nameScope.Find<TextBox>("ValueUInt16");
        _int32 = nameScope.Find<TextBox>("ValueInt32");
        _uInt32 = nameScope.Find<TextBox>("ValueUInt32");
        _int64 = nameScope.Find<TextBox>("ValueInt64");
        _uInt64 = nameScope.Find<TextBox>("ValueUInt64");
        _float32 = nameScope.Find<TextBox>("ValueFloat");
        _float64 = nameScope.Find<TextBox>("ValueDouble");
        _ascii = nameScope.Find<TextBox>("ValueAscii");
        _utf8 = nameScope.Find<TextBox>("ValueUTF8");
        _utf32 = nameScope.Find<TextBox>("ValueUTF32");
    }

    public void Apply(in HexDataInspectorSnapshot snapshot)
    {
        SetText(_length, snapshot.Length);
        SetText(_offset, snapshot.Offset);
        SetText(_remaining, snapshot.Remaining);
        SetText(_hex, snapshot.Hex);
        SetText(_binary8Bit, snapshot.Binary8Bit);
        SetText(_boolean, snapshot.Boolean);
        SetText(_int8, snapshot.Int8);
        SetText(_int16, snapshot.Int16);
        SetText(_uInt16, snapshot.UInt16);
        SetText(_int32, snapshot.Int32);
        SetText(_uInt32, snapshot.UInt32);
        SetText(_int64, snapshot.Int64);
        SetText(_uInt64, snapshot.UInt64);
        SetText(_float32, snapshot.Float32);
        SetText(_float64, snapshot.Float64);
        SetText(_ascii, snapshot.Ascii);
        SetText(_utf8, snapshot.Utf8);
        SetText(_utf32, snapshot.Utf32);
    }

    static void SetText(TextBox? textBox, string value)
    {
        if (textBox is not null)
        {
            textBox.Text = value;
        }
    }
}
