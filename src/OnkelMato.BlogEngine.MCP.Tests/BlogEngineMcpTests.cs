using FluentAssertions;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.MCP;

namespace OnkelMato.BlogEngine.MCP.Tests;

[TestFixture]
public sealed class BlogEngineMcpTests
{
    [Test]
    public void GetHelp_DescribesBlogScopedResources()
    {
        var help = BlogEngineMcpResources.GetHelp();

        help.Should().Contain("Every blog resource includes the blog ID");
        help.Should().Contain("Draft posts and unpublished images");
    }

    [Test]
    public void ListBlogs_ThrowsWhenMcpIsDisabled()
    {
        var options = Substitute.For<IOptionsMonitor<BlogConfiguration>>();
        options.CurrentValue.Returns(new BlogConfiguration { EnableMcpServer = false });

        var action = () => BlogEngineMcpTools.ListBlogs(null!, options);

        action.Should().Throw<McpException>().WithMessage("The MCP server is disabled.");
    }
}
