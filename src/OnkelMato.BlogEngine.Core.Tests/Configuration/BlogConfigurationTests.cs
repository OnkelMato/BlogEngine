using FluentAssertions;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;

namespace OnkelMato.BlogEngine.Core.Tests.Configuration;

[TestFixture]
public sealed class BlogConfigurationTests
{
    [Test]
    public void Defaults_KeepAdministrationAndOptionalApisDisabled()
    {
        var configuration = new BlogConfiguration();

        configuration.AllowAdministration.Should().BeFalse();
        configuration.EnableRestEndpoints.Should().BeFalse();
        configuration.EnableMcpServer.Should().BeFalse();
    }

    [Test]
    public void Defaults_ProvidePagingAndLanguage()
    {
        var configuration = new BlogConfiguration();

        configuration.PostsPerPage.Should().BeGreaterThan(0);
        configuration.Language.Should().NotBeNullOrWhiteSpace();
    }
}
