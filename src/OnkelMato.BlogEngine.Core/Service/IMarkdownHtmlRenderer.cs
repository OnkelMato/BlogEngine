namespace OnkelMato.BlogEngine.Core.Service;

/// <summary>Renders Markdown with the application's configured pipeline and applies its HTML security policy.</summary>
public interface IMarkdownHtmlRenderer
{
    string RenderToHtml(string markdown);
}
