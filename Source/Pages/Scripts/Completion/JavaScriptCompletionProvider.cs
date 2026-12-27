using System.Text.RegularExpressions;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Pages.Scripts.Completion;

public static class JavaScriptCompletionProvider
{
    public static ScriptCompletionResult GetCompletions(
        string documentText,
        int caretOffset,
        ScriptHookType hookType,
        ScriptCompletionContext? context = null,
        bool explicitTrigger = false)
    {
        ArgumentNullException.ThrowIfNull(documentText);
        context ??= ScriptCompletionContext.Empty;

        caretOffset = Math.Clamp(caretOffset, 0, documentText.Length);
        var lineStart = JsCompletionLineScanner.FindCurrentLineStart(documentText, caretOffset);
        var linePrefix = documentText[lineStart..caretOffset];

        // Do not auto-trigger inside line comments.
        if (JsCompletionLineScanner.IsInsideSingleLineComment(linePrefix))
        {
            return ScriptCompletionResult.None;
        }

        // 1. Live saved profile or session-store key string argument completion
        var callMatch = JsCompletionLineScanner.CallStringArgRegex().Match(linePrefix);
        if (callMatch.Success)
        {
            return BuildCallArgumentCompletions(documentText, caretOffset, callMatch, context);
        }

        // 2. Member dot-completion (`client.`, `message.`, `state.`, `console.`, `JSON.`, or inferred message var)
        var memberMatch = JsCompletionLineScanner.MemberAccessRegex().Match(linePrefix);
        if (memberMatch.Success)
        {
            var rawOwner = memberMatch.Groups["owner"].Value;
            var memberPrefix = memberMatch.Groups["prefix"].Value;
            var resolvedOwner = JsCompletionLineScanner.ResolveOwnerType(rawOwner, documentText);

            var items = BuildMemberCompletions(resolvedOwner, memberPrefix, hookType);
            if (items.Count == 0)
            {
                return ScriptCompletionResult.None;
            }

            return new ScriptCompletionResult(
                ReplaceStartOffset: caretOffset - memberPrefix.Length,
                ReplaceLength: memberPrefix.Length,
                Items: items);
        }

        // 3. Top-level globals, ES2023 built-ins & snippets
        var identifierPrefix = JsCompletionLineScanner.ExtractTrailingIdentifier(linePrefix);
        if (!explicitTrigger && identifierPrefix.Length < 2)
        {
            return ScriptCompletionResult.None;
        }

        var globalItems = BuildGlobalCompletions(identifierPrefix, hookType);
        if (globalItems.Count == 0)
        {
            return ScriptCompletionResult.None;
        }

        return new ScriptCompletionResult(
            ReplaceStartOffset: caretOffset - identifierPrefix.Length,
            ReplaceLength: identifierPrefix.Length,
            Items: globalItems);
    }

    static ScriptCompletionResult BuildCallArgumentCompletions(
        string documentText,
        int caretOffset,
        Match callMatch,
        ScriptCompletionContext context)
    {
        var clientCall = callMatch.Groups["clientCall"].Value;
        var quote = callMatch.Groups["quote"].Value;
        var typedArg = callMatch.Groups["arg"].Value;

        IReadOnlyList<string> candidates;
        string badge;
        string descriptionPrefix;

        if (!string.IsNullOrEmpty(clientCall))
        {
            (candidates, badge, descriptionPrefix) = clientCall switch
            {
                "connect" => (context.ConnectionNames, "profile", "Saved Connection profile"),
                "publishItem" => (context.PublishItemNames, "publish", "Saved Publish template"),
                _ => (context.SubscriptionItemNames, "sub", "Saved Subscription template")
            };
        }
        else
        {
            candidates = context.StateKeys;
            badge = "state";
            descriptionPrefix = "Active session store key";
        }

        if (candidates.Count == 0)
        {
            return ScriptCompletionResult.None;
        }

        var quoteChar = string.IsNullOrEmpty(quote) ? '"' : quote[0];
        var hasClosingQuote = !string.IsNullOrEmpty(quote) &&
                              caretOffset < documentText.Length &&
                              documentText[caretOffset] == quoteChar;

        var items = new List<ScriptCompletionItem>();
        foreach (var candidate in candidates.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(typedArg) &&
                !candidate.Contains(typedArg, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var escaped = candidate.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace(quoteChar.ToString(), $"\\{quoteChar}", StringComparison.Ordinal);

            string insertText;
            if (string.IsNullOrEmpty(quote))
            {
                insertText = $"{quoteChar}{escaped}{quoteChar}";
            }
            else if (hasClosingQuote)
            {
                insertText = escaped;
            }
            else
            {
                insertText = $"{escaped}{quoteChar}";
            }

            var startsWith = candidate.StartsWith(typedArg, StringComparison.OrdinalIgnoreCase);
            items.Add(new ScriptCompletionItem(
                Label: candidate,
                InsertText: insertText,
                CursorOffsetFromEnd: 0,
                Badge: badge,
                Signature: $"\"{candidate}\"",
                Description: $"{descriptionPrefix}: '{candidate}'",
                Priority: startsWith ? 10 : 5));
        }

        var ordered = items
            .OrderByDescending(i => i.Priority)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ScriptCompletionResult(
            ReplaceStartOffset: caretOffset - typedArg.Length,
            ReplaceLength: typedArg.Length,
            Items: ordered);
    }

    static List<ScriptCompletionItem> BuildMemberCompletions(string owner, string prefix, ScriptHookType hookType)
    {
        var items = new List<ScriptCompletionItem>();

        foreach (var entry in ScriptApiCatalog.Entries)
        {
            if (!string.Equals(entry.OwnerObject, owner, StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.Equals(owner, "message", StringComparison.Ordinal) && !entry.Supports(hookType))
            {
                continue;
            }

            if (!JsCompletionLineScanner.MatchesPrefix(entry.MemberName, prefix))
            {
                continue;
            }

            items.Add(new ScriptCompletionItem(
                Label: entry.MemberName,
                InsertText: entry.InsertText,
                CursorOffsetFromEnd: entry.CursorOffsetFromEnd,
                Badge: entry.Badge,
                Signature: entry.Signature,
                Description: JsCompletionLineScanner.StripMarkdownBackticks(entry.SummaryMarkdown),
                Priority: entry.MemberName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 10 : 5));
        }

        foreach (var extra in GetExtraMembers(owner, hookType))
        {
            if (JsCompletionLineScanner.MatchesPrefix(extra.Label, prefix) &&
                items.All(i => !string.Equals(i.Label, extra.Label, StringComparison.Ordinal)))
            {
                items.Add(extra);
            }
        }

        return [.. items
            .OrderByDescending(i => i.Priority)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)];
    }

    static IEnumerable<ScriptCompletionItem> GetExtraMembers(string owner, ScriptHookType hookType)
    {
        switch (owner)
        {
            case "client" when hookType is ScriptHookType.Workflow or ScriptHookType.AutoResponder:
                yield return new ScriptCompletionItem("delay", "delay(500)", 4, "async", "await client.delay(ms)", "Asynchronously pauses execution for the given duration in milliseconds.", 8);
                break;

            case "message":
                yield return new ScriptCompletionItem("correlationDataText", "correlationDataText", 0, "prop", "message.correlationDataText : string | null", "UTF-8 string representation of MQTT 5.0 CorrelationData.", 8);
                yield return new ScriptCompletionItem("messageExpiryInterval", "messageExpiryInterval", 0, "prop", "message.messageExpiryInterval : number", "MQTT 5.0 Message Expiry Interval in seconds.", 8);
                yield return new ScriptCompletionItem("payloadFormatIndicator", "payloadFormatIndicator", 0, "prop", "message.payloadFormatIndicator : 0 | 1", "MQTT 5.0 Payload Format Indicator (0 = Unspecified, 1 = CharacterData).", 8);
                break;

            case "state":
                yield return new ScriptCompletionItem("delete", "delete(\"\")", 2, "fn", "state.delete(key) : boolean", "Alias for state.remove(key).", 8);
                break;

            case "console":
                yield return new ScriptCompletionItem("info", "info()", 1, "fn", "console.info(...values)", "Logs an [INFO] line to the Script Console.", 8);
                yield return new ScriptCompletionItem("debug", "debug()", 1, "fn", "console.debug(...values)", "Logs a [DEBUG] line to the Script Console.", 8);
                break;

            case "JSON":
                yield return new ScriptCompletionItem("parse", "parse()", 1, "fn", "JSON.parse(text)", "Parses a JSON string into a JavaScript value.", 10);
                yield return new ScriptCompletionItem("stringify", "stringify()", 1, "fn", "JSON.stringify(value, replacer?, space?)", "Serializes a JavaScript value into a JSON string.", 10);
                break;
        }
    }

    static List<ScriptCompletionItem> BuildGlobalCompletions(string prefix, ScriptHookType hookType)
    {
        var candidates = new List<ScriptCompletionItem>();

        if (hookType is ScriptHookType.Workflow or ScriptHookType.AutoResponder)
        {
            candidates.Add(new ScriptCompletionItem(
                "client",
                "client",
                0,
                "obj",
                "client : MqttScriptClient",
                "Controls MQTT connections, subscriptions, publishes, and message waiting.",
                15));
        }

        if (hookType is not ScriptHookType.Workflow)
        {
            candidates.Add(new ScriptCompletionItem(
                "message",
                "message",
                0,
                "obj",
                "message : ScriptMqttMessage",
                "Current MQTT message with topic, payload, bytes (Uint8Array), json(), and MQTT 5 properties.",
                15));
        }

        candidates.Add(new ScriptCompletionItem(
            "state",
            "state",
            0,
            "obj",
            "state : ScriptSessionStore",
            "In-memory key-value store persisted across script executions (get, set, increment, remove, clear).",
            14));

        candidates.Add(new ScriptCompletionItem(
            "console",
            "console",
            0,
            "obj",
            "console : ScriptConsole",
            "Writes timestamped diagnostic output to the Script Console (log, info, warn, error, debug).",
            14));

        candidates.Add(new ScriptCompletionItem(
            "log",
            "log()",
            1,
            "fn",
            "log(...values)",
            "Shortcut for console.log(...values).",
            12));

        if (hookType is ScriptHookType.Workflow or ScriptHookType.AutoResponder)
        {
            candidates.Add(new ScriptCompletionItem(
                "delay",
                "delay(500)",
                4,
                "async",
                "await delay(milliseconds)",
                "Asynchronously pauses execution without blocking the UI thread.",
                13));

            candidates.Add(new ScriptCompletionItem(
                "sleep",
                "sleep(500)",
                4,
                "async",
                "await sleep(milliseconds)",
                "Alias for await delay(milliseconds).",
                11));

            candidates.Add(new ScriptCompletionItem(
                "await",
                "await ",
                0,
                "kw",
                "await <promise>",
                "Awaits an asynchronous client operation or delay.",
                12));
        }

        candidates.AddRange(
        [
            new ScriptCompletionItem("DataView", "DataView(message.bytes.buffer)", 0, "class", "new DataView(buffer)", "Reads binary multi-byte integers and floats with explicit endianness.", 11),
            new ScriptCompletionItem("Uint8Array", "Uint8Array([])", 2, "class", "new Uint8Array(bytes)", "Typed byte array for raw binary MQTT payloads.", 10),
            new ScriptCompletionItem("JSON", "JSON", 0, "obj", "JSON.parse / JSON.stringify", "Built-in JSON parser and serializer.", 11),
            new ScriptCompletionItem("const", "const ", 0, "kw", "const name = value;", "Declares a block-scoped constant.", 9),
            new ScriptCompletionItem("let", "let ", 0, "kw", "let name = value;", "Declares a block-scoped mutable variable.", 9),
            new ScriptCompletionItem("return", "return ", 0, "kw", "return value;", "Returns the script result, decoded payload, or auto-responder reply.", 10)
        ]);

        return [.. candidates
            .Where(c => JsCompletionLineScanner.MatchesPrefix(c.Label, prefix))
            .Select(c => c with
            {
                Priority = c.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? c.Priority + 5 : c.Priority
            })
            .OrderByDescending(c => c.Priority)
            .ThenBy(c => c.Label, StringComparer.OrdinalIgnoreCase)];
    }
}
