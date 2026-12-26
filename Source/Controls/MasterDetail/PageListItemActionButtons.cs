using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using mqttMultimeter.Common;

namespace mqttMultimeter.Controls;

public sealed class PageListItemActionButtons : TemplatedControl
{
    public static readonly StyledProperty<IPageItemsList?> ItemsListProperty =
        AvaloniaProperty.Register<PageListItemActionButtons, IPageItemsList?>(nameof(ItemsList));

    public static readonly StyledProperty<object?> ItemProperty =
        AvaloniaProperty.Register<PageListItemActionButtons, object?>(nameof(Item));

    Button? _moveUpButton;
    Button? _moveDownButton;
    Button? _deleteButton;

    public IPageItemsList? ItemsList
    {
        get => GetValue(ItemsListProperty);
        set => SetValue(ItemsListProperty, value);
    }

    public object? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_moveUpButton is not null)
        {
            _moveUpButton.Click -= OnMoveUpClick;
        }

        if (_moveDownButton is not null)
        {
            _moveDownButton.Click -= OnMoveDownClick;
        }

        if (_deleteButton is not null)
        {
            _deleteButton.Click -= OnDeleteClick;
        }

        _moveUpButton = e.NameScope.Find<Button>("PART_MoveUpButton");
        _moveDownButton = e.NameScope.Find<Button>("PART_MoveDownButton");
        _deleteButton = e.NameScope.Find<Button>("PART_DeleteButton");

        if (_moveUpButton is not null)
        {
            _moveUpButton.Click += OnMoveUpClick;
        }

        if (_moveDownButton is not null)
        {
            _moveDownButton.Click += OnMoveDownClick;
        }

        if (_deleteButton is not null)
        {
            _deleteButton.Click += OnDeleteClick;
        }
    }

    void OnMoveUpClick(object? sender, RoutedEventArgs e) => ItemsList?.MoveItemUp(Item);

    void OnMoveDownClick(object? sender, RoutedEventArgs e) => ItemsList?.MoveItemDown(Item);

    void OnDeleteClick(object? sender, RoutedEventArgs e) => ItemsList?.RemoveItem(Item);
}
