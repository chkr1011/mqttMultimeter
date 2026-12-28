using System.Collections.ObjectModel;
using mqttMultimeter.Pages.Scripts.Completion;
using mqttMultimeter.Pages.Scripts.Reference;
using mqttMultimeter.Services.Scripting;
using ReactiveUI;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptItemViewModel
{
    public event Action<string>? InsertSnippetRequested;

    public string ModeOverviewMarkdown => ScriptApiCatalog.GetModeOverviewMarkdown(HookType);

    public bool IsReferenceVisible
    {
        get;
        set
        {
            if (field != value)
            {
                this.RaiseAndSetIfChanged(ref field, value);
                if (value)
                {
                    RebuildReferenceItems();
                }
            }
        }
    } = true;

    public string ReferenceFilterText
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                this.RaiseAndSetIfChanged(ref field, value);
                RebuildReferenceItems();
            }
        }
    } = string.Empty;

    public ObservableCollection<ScriptReferenceItemViewModel> ReferenceItems { get; } = [];

    public ObservableCollection<ScriptReferenceItemViewModel> SavedProfileItems { get; } = [];

    public bool HasSavedProfileItems => SavedProfileItems.Count > 0;

    public void RefreshReferenceItems()
    {
        RebuildReferenceItems();
    }

    public void RequestSnippetInsertion(string snippet)
    {
        if (!string.IsNullOrEmpty(snippet))
        {
            InsertSnippetRequested?.Invoke(snippet);
        }
    }

    void RebuildReferenceItems()
    {
        var filter = ReferenceFilterText?.Trim() ?? string.Empty;

        ReferenceItems.Clear();
        foreach (var entry in ScriptApiCatalog.Entries)
        {
            if (!entry.Supports(HookType))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(filter) &&
                !entry.Signature.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.MemberName.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.Category.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.SummaryMarkdown.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ReferenceItems.Add(new ScriptReferenceItemViewModel(
                entry.Category,
                entry.Badge,
                entry.Signature,
                entry.SummaryMarkdown,
                entry.SnippetToInsert,
                RequestSnippetInsertion));
        }

        SavedProfileItems.Clear();
        if (HookType is ScriptHookType.Workflow or ScriptHookType.AutoResponder)
        {
            var ctx = OwnerPage.GetCompletionContext();
            if (HookType == ScriptHookType.Workflow)
            {
                AddProfileSnippets(
                    ctx.ConnectionNames,
                    badge: "connection",
                    commandName: "connect",
                    filter: filter,
                    signatureBuilder: name => $"client.connect(\"{name}\")",
                    summaryBuilder: name => $"Connects saved profile **{name}**.",
                    snippetBuilder: escaped => $"await client.connect(\"{escaped}\");");
            }

            AddProfileSnippets(
                ctx.PublishItemNames,
                badge: "publish",
                commandName: "publishItem",
                filter: filter,
                signatureBuilder: name => $"client.publishItem(\"{name}\")",
                summaryBuilder: name => $"Publishes saved template **{name}**.",
                snippetBuilder: escaped => $"await client.publishItem(\"{escaped}\");");

            if (HookType == ScriptHookType.Workflow)
            {
                AddProfileSnippets(
                    ctx.SubscriptionItemNames,
                    badge: "subscribe",
                    commandName: "subscribeItem",
                    filter: filter,
                    signatureBuilder: name => $"client.subscribeItem(\"{name}\")",
                    summaryBuilder: name => $"Subscribes saved template **{name}**.",
                    snippetBuilder: escaped => $"await client.subscribeItem(\"{escaped}\");");
            }
        }

        this.RaisePropertyChanged(nameof(HasSavedProfileItems));
    }

    void AddProfileSnippets(
        IReadOnlyList<string> profileNames,
        string badge,
        string commandName,
        string filter,
        Func<string, string> signatureBuilder,
        Func<string, string> summaryBuilder,
        Func<string, string> snippetBuilder)
    {
        foreach (var profileName in profileNames)
        {
            if (string.IsNullOrWhiteSpace(profileName) || !MatchesFilter(profileName, commandName, filter))
            {
                continue;
            }

            var escaped = EscapeJsString(profileName);
            SavedProfileItems.Add(new ScriptReferenceItemViewModel(
                "Saved Profiles",
                badge,
                signatureBuilder(profileName),
                summaryBuilder(profileName),
                snippetBuilder(escaped),
                RequestSnippetInsertion));
        }
    }

    static bool MatchesFilter(string profileName, string commandName, string filter)
    {
        if (string.IsNullOrEmpty(filter))
        {
            return true;
        }

        return profileName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               commandName.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    static string EscapeJsString(string value)
    {
        return value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
    }
}
