namespace mqttMultimeter.Pages.Scripts.Completion;

public sealed class ScriptCompletionContext
{
    public static ScriptCompletionContext Empty { get; } = new();

    public IReadOnlyList<string> ConnectionNames { get; init; } = [];

    public IReadOnlyList<string> PublishItemNames { get; init; } = [];

    public IReadOnlyList<string> SubscriptionItemNames { get; init; } = [];

    public IReadOnlyList<string> StateKeys { get; init; } = [];
}

public sealed record ScriptCompletionItem(
    string Label,
    string InsertText,
    int CursorOffsetFromEnd,
    string Badge,
    string Signature,
    string Description,
    double Priority = 0);

public sealed record ScriptCompletionResult(
    int ReplaceStartOffset,
    int ReplaceLength,
    IReadOnlyList<ScriptCompletionItem> Items)
{
    public static ScriptCompletionResult None { get; } = new(0, 0, []);

    public bool HasItems => Items.Count > 0;
}
