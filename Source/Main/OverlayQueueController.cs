namespace mqttMultimeter.Main;

internal sealed class OverlayQueueController
{
    readonly Queue<object> _pendingOverlays = new();

    public event EventHandler? CurrentContentChanged;

    public object? CurrentContent { get; private set; }

    public void Show(object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (CurrentContent is null)
        {
            CurrentContent = content;
            CurrentContentChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (ReferenceEquals(CurrentContent, content) || _pendingOverlays.Contains(content))
        {
            return;
        }

        _pendingOverlays.Enqueue(content);
    }

    public void Close(object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (ReferenceEquals(CurrentContent, content))
        {
            CurrentContent = _pendingOverlays.Count > 0 ? _pendingOverlays.Dequeue() : null;
            CurrentContentChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_pendingOverlays.Count == 0)
        {
            return;
        }

        var remaining = _pendingOverlays.Where(item => !ReferenceEquals(item, content)).ToList();
        _pendingOverlays.Clear();
        foreach (var item in remaining)
        {
            _pendingOverlays.Enqueue(item);
        }
    }
}
