using ReactiveUI;

namespace mqttMultimeter.Common;

public abstract class EnumViewModel(object? displayValue) : BaseViewModel
{
    public object? DisplayValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = displayValue;
}

public class EnumViewModel<TEnum>(object? displayValue, TEnum value) : EnumViewModel(displayValue) where TEnum : Enum
{
    public EnumViewModel(TEnum value)
        : this(Convert.ToString(value) ?? string.Empty, value)
    {
    }

    public TEnum Value { get; } = value;
}