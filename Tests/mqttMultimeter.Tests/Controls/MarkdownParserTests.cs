using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Controls.Markdown;

namespace mqttMultimeter.Tests.Controls;

[TestClass]
public sealed class MarkdownParserTests
{
    [TestMethod]
    public void Parse_GitHubReleaseNotes_ExtractsHeadingsListsBoldAndLinks()
    {
        const string markdown = """
                                ## What's Changed
                                * Fix `TopicExplorer` crash by @dev in https://github.com/chkr1011/mqttMultimeter/pull/121
                                * Add **Light/Dark** theme and *modern* styles

                                **Full Changelog**: https://github.com/chkr1011/mqttMultimeter/compare/v1.10.0...v2026.12.0
                                """;

        var blocks = MarkdownParser.Parse(markdown);

        Assert.HasCount(4, blocks);

        var heading = blocks[0] as MarkdownHeadingBlock;
        Assert.IsNotNull(heading);
        Assert.AreEqual(2, heading.Level);
        Assert.AreEqual("What's Changed", ((MarkdownTextInline)heading.Inlines[0]).Text);

        var firstItem = blocks[1] as MarkdownListItemBlock;
        Assert.IsNotNull(firstItem);
        Assert.AreEqual("•", firstItem.Marker);
        Assert.IsInstanceOfType<MarkdownTextInline>(firstItem.Inlines[0]);
        Assert.AreEqual("TopicExplorer", ((MarkdownCodeInline)firstItem.Inlines[1]).Code);
        var prLink = (MarkdownLinkInline)firstItem.Inlines[3];
        Assert.AreEqual("#121", prLink.Label);
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/pull/121", prLink.Url);

        var secondItem = blocks[2] as MarkdownListItemBlock;
        Assert.IsNotNull(secondItem);
        Assert.AreEqual("Light/Dark", ((MarkdownBoldInline)secondItem.Inlines[1]).Text);
        Assert.AreEqual("modern", ((MarkdownItalicInline)secondItem.Inlines[3]).Text);

        var footer = blocks[3] as MarkdownParagraphBlock;
        Assert.IsNotNull(footer);
        Assert.AreEqual("Full Changelog", ((MarkdownBoldInline)footer.Inlines[0]).Text);
        var compareLink = (MarkdownLinkInline)footer.Inlines[2];
        Assert.AreEqual("v1.10.0...v2026.12.0", compareLink.Label);
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/compare/v1.10.0...v2026.12.0", compareLink.Url);
    }

    [TestMethod]
    public void Parse_SupportsOrderedListsCodeBlocksDividersAndMarkdownLinks()
    {
        const string markdown = """
                                1. Download [latest release](https://github.com/chkr1011/mqttMultimeter/releases)
                                2. Ignore [unsafe link](javascript:alert(1))

                                ---

                                ```
                                dotnet build
                                ```
                                """;

        var blocks = MarkdownParser.Parse(markdown);

        Assert.HasCount(4, blocks);

        var item1 = (MarkdownListItemBlock)blocks[0];
        Assert.AreEqual("1.", item1.Marker);
        var link = (MarkdownLinkInline)item1.Inlines[1];
        Assert.AreEqual("latest release", link.Label);
        Assert.AreEqual("https://github.com/chkr1011/mqttMultimeter/releases", link.Url);

        var item2 = (MarkdownListItemBlock)blocks[1];
        Assert.AreEqual("2.", item2.Marker);
        Assert.IsInstanceOfType<MarkdownTextInline>(item2.Inlines[1]);
        Assert.AreEqual("unsafe link", ((MarkdownTextInline)item2.Inlines[1]).Text);

        Assert.IsInstanceOfType<MarkdownDividerBlock>(blocks[2]);

        var codeBlock = (MarkdownCodeBlock)blocks[3];
        Assert.AreEqual("dotnet build", codeBlock.Code);
    }
}
