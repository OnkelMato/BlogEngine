using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Markdig;
using OnkelMato.BlogEngine.Core.Service;

namespace OnkelMato.BlogEngine.Web.Markdown;

public sealed class MarkdownPipelineFactory : IMarkdownPipelineFactory
{
    private readonly Lazy<MarkdownPipeline> _pipeline;

    public MarkdownPipelineFactory(IEnumerable<IMarkdownExtension> extensions)
    {
        var registeredExtensions = extensions.ToArray();
        _pipeline = new Lazy<MarkdownPipeline>(() =>
        {
            var builder = new MarkdownPipelineBuilder();
            foreach (var extension in registeredExtensions)
                builder.Extensions.Add(extension);
            return builder.Build();
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public MarkdownPipeline CreatePipeline() => _pipeline.Value;
}
