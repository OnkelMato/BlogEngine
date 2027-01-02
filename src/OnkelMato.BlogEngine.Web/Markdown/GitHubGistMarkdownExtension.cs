using System;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace OnkelMato.BlogEngine.Web.Markdown;

/// <summary>Parses standalone GitHub Gist directives into client-rendered embed placeholders.</summary>
public sealed class GitHubGistMarkdownExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        pipeline.BlockParsers.Insert(0, new GitHubGistBlockParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer htmlRenderer)
            htmlRenderer.ObjectRenderers.AddIfNotAlready<HtmlGitHubGistBlockRenderer>();
    }
}

internal sealed class GitHubGistBlock(BlockParser parser) : LeafBlock(parser)
{
    public string GistUser { get; init; } = string.Empty;
    public string GistId { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
}

internal sealed class GitHubGistBlockParser : BlockParser
{
    private static readonly Regex Directive = new(
        "^:::gist\\s+(?:(?<pathUser>[A-Za-z0-9-]+)/)?(?<id>[A-Za-z0-9]+)\\s+(?:user=(?<user>[A-Za-z0-9-]+)\\s+)?file=(?:\"(?<double>[^\"]+)\"|'(?<single>[^']+)'|(?<bare>[^\\s]+))\\s*:::$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));

    public GitHubGistBlockParser()
    {
        OpeningCharacters = [':'];
    }

    public override BlockState TryOpen(BlockProcessor processor)
    {
        if (processor.IsCodeIndent)
            return BlockState.None;

        var line = processor.Line;
        var start = line.Start;
        Match match;
        try
        {
            match = Directive.Match(line.ToString().Trim());
        }
        catch (RegexMatchTimeoutException)
        {
            return BlockState.None;
        }
        if (!match.Success)
            return BlockState.None;

        var fileName = match.Groups["double"].Success ? match.Groups["double"].Value
            : match.Groups["single"].Success ? match.Groups["single"].Value
            : match.Groups["bare"].Value;

        processor.NewBlocks.Push(new GitHubGistBlock(this)
        {
            GistUser = match.Groups["user"].Success ? match.Groups["user"].Value : match.Groups["pathUser"].Value,
            GistId = match.Groups["id"].Value,
            FileName = fileName,
            Span = new SourceSpan(start, line.End),
            Line = processor.LineIndex,
            Column = processor.Column
        });

        return BlockState.Break;
    }
}

internal sealed class HtmlGitHubGistBlockRenderer : HtmlObjectRenderer<GitHubGistBlock>
{
    protected override void Write(HtmlRenderer renderer, GitHubGistBlock block)
    {
        var gistPath = string.IsNullOrEmpty(block.GistUser)
            ? block.GistId
            : $"{block.GistUser}/{block.GistId}";
        renderer.Write("<div class=\"github-gist-embed\"><script src=\"https://gist.github.com/");
        renderer.WriteEscape(gistPath);
        renderer.Write(".js?file=");
        renderer.WriteEscape(Uri.EscapeDataString(block.FileName));
        renderer.Write("\"></script><noscript><a href=\"https://gist.github.com/");
        renderer.WriteEscape(gistPath);
        renderer.Write("\" rel=\"noopener noreferrer\">View ");
        renderer.WriteEscape(block.FileName);
        renderer.Write(" on GitHub Gist</a></noscript></div>");
        renderer.WriteLine();
    }
}
