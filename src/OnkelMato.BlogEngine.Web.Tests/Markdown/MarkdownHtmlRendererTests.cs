using FluentAssertions;
using NUnit.Framework;
using OnkelMato.BlogEngine.Web.Markdown;

namespace OnkelMato.BlogEngine.Web.Tests.Markdown;

[TestFixture]
public sealed class MarkdownHtmlRendererTests
{
    private static MarkdownHtmlRenderer CreateRenderer()
    {
        var pipelineFactory = new MarkdownPipelineFactory([new GitHubGistMarkdownExtension()]);
        return new MarkdownHtmlRenderer(pipelineFactory);
    }

    [Test]
    public void RenderToHtml_UsesMarkdigAndRetainsGistExtensionEmbed()
    {
        var html = CreateRenderer().RenderToHtml("**bold**\n\n:::gist abc123 user=octocat file=hello.js :::");

        html.Should().Contain("<strong>bold</strong>");
        html.Should().Contain("<script src=\"https://gist.github.com/octocat/abc123.js?file=hello.js\"></script>");
    }

    [Test]
    public void RenderToHtml_RendersPipeTableWithHeadersAndCells()
    {
        var html = CreateRenderer().RenderToHtml("""
            | Item | Quantity |
            | --- | ---: |
            | **Apples** | 3 |
            """);

        html.Should().ContainAll("<table>", "<thead>", "<th>Item</th>", "<tbody>",
            "<td><strong>Apples</strong></td>")
            .And.MatchRegex("""<th style="text-align:\s*right;?">Quantity</th>""")
            .And.MatchRegex("""<td style="text-align:\s*right;?">3</td>""");
    }

    [Test]
    public void RenderToHtml_DisablesRawHtmlAndRemovesUnsafeLinks()
    {
        var html = CreateRenderer().RenderToHtml("<script>alert(1)</script>\n\n[bad](javascript:alert%281%29)");

        html.Should().NotContain("<script>alert(1)</script>");
        html.Should().NotContain("href=\"javascript:");
    }
}
