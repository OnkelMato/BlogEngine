using Markdig;

namespace OnkelMato.BlogEngine.Core.Service;

public interface IMarkdownPipelineFactory
{
    MarkdownPipeline CreatePipeline();
}
