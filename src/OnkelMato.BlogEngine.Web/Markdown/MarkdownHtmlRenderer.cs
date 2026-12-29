using System;
using Ganss.Xss;
using Markdig;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Web.Markdown;

public sealed class MarkdownHtmlRenderer(IMarkdownPipelineFactory pipelineFactory) : IMarkdownHtmlRenderer
{
    private readonly IMarkdownPipelineFactory _pipelineFactory = pipelineFactory ?? throw new ArgumentNullException(nameof(pipelineFactory));

    public string RenderToHtml(string markdown)
    {
        var rendered = Markdig.Markdown.ToHtml(markdown ?? string.Empty, _pipelineFactory.CreatePipeline());
        var sanitizer = new HtmlSanitizer();

        // Gists are rendered by our trusted Markdig extension as an external script.
        // Keep only that exact script source; all other scripts and unsafe attributes
        // remain disallowed by HtmlSanitizer's allow-list.
        sanitizer.AllowedTags.Add("script");
        sanitizer.AllowedAttributes.Add("src");
        sanitizer.FilterUrl += (_, args) =>
        {
            if (string.Equals(args.Tag.LocalName, "script", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(args.OriginalUrl, UriKind.Absolute, out var uri) &&
                    string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(uri.Host, "gist.github.com", StringComparison.OrdinalIgnoreCase) &&
                    uri.AbsolutePath.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
                {
                    args.SanitizedUrl = uri.AbsoluteUri;
                }
                else
                {
                    args.SanitizedUrl = null;
                }
            }
        };

        return sanitizer.Sanitize(rendered);
    }
}
