using System;
using ReactiveUI;

namespace mqttMultimeter.Common;

public class EnumViewModel<TEnum>(object? displayValue, TEnum value) : BaseViewModel where TEnum : Enum
{
    public EnumViewModel(TEnum value)
        : this(Convert.ToString(value) ?? string.Empty, value)
    {
    }

    public object? DisplayValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = displayValue;

    public TEnum Value { get; } = value;
}