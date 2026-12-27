namespace mqttMultimeter.Pages.Scripts.Reference;

public sealed class ScriptReferenceItemViewModel
{
    readonly Action<string> _insertCallback;

    public ScriptReferenceItemViewModel(
        string category,
        string badge,
        string signature,
        string summaryMarkdown,
        string snippetToInsert,
        Action<string> insertCallback)
    {
        Category = category;
        Badge = badge;
        Signature = signature;
        SummaryMarkdown = summaryMarkdown;
        SnippetToInsert = snippetToInsert;
        _insertCallback = insertCallback ?? throw new ArgumentNullException(nameof(insertCallback));
    }

    public string Category { get; }

    public string Badge { get; }

    public string Signature { get; }

    public string SummaryMarkdown { get; }

    public string SnippetToInsert { get; }

    public void Insert()
    {
        _insertCallback(SnippetToInsert);
    }
}
