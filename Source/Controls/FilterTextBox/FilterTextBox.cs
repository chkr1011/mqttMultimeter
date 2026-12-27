using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;

namespace mqttMultimeter.Controls;

public sealed class FilterTextBox : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<FilterTextBox, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> PlaceholderTextProperty =
        AvaloniaProperty.Register<FilterTextBox, string?>(nameof(PlaceholderText));

    public static readonly StyledProperty<ICommand?> ClearCommandProperty =
        AvaloniaProperty.Register<FilterTextBox, ICommand?>(nameof(ClearCommand));

    public static readonly StyledProperty<bool> HasTextProperty =
        AvaloniaProperty.Register<FilterTextBox, bool>(nameof(HasText));

    Button? _clearButton;

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? PlaceholderText
    {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public ICommand? ClearCommand
    {
        get => GetValue(ClearCommandProperty);
        set => SetValue(ClearCommandProperty, value);
    }

    public bool HasText
    {
        get => GetValue(HasTextProperty);
        private set => SetValue(HasTextProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_clearButton is not null)
        {
            _clearButton.Click -= OnClearButtonClick;
        }

        _clearButton = e.NameScope.Find<Button>("PART_ClearButton");
        if (_clearButton is not null)
        {
            _clearButton.Click += OnClearButtonClick;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TextProperty)
        {
            HasText = !string.IsNullOrEmpty(change.GetNewValue<string?>());
        }
    }

    void OnClearButtonClick(object? sender, RoutedEventArgs e)
    {
        if (ClearCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
            return;
        }

        Text = string.Empty;
    }
}
