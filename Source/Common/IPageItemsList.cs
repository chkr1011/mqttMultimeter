namespace mqttMultimeter.Common;

public interface IPageItemsList
{
    void MoveItemDown(object? item);

    void MoveItemUp(object? item);

    void RemoveItem(object? item);
}
