using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using FluentAssertions;
using JWT;
using JWT.Algorithms;
using JWT.Serializers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using NUnit.Framework;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Database;
using OnkelMato.BlogEngine.Core.Database.Entity;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;
using OnkelMato.BlogEngine.Core.Service;
using OnkelMato.BlogEngine.Pages;

namespace OnkelMato.BlogEngine.Core.Tests.Repository;

public sealed class JwtImportTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task JwtImport_VerifiesExistingRs256ExportsOnlyAgainstConfiguredCertificates(bool trustedSigner)
    {
        using var trustedKey = RSA.Create(2048);
        using var otherKey = RSA.Create(2048);
        using var trustedCertificate = CreateSigningCertificate(trustedKey);
        using var otherCertificate = CreateSigningCertificate(otherKey);
        var certificatePath = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(certificatePath, trustedCertificate.ExportCertificatePem());
            var configuration = Substitute.For<IOptionsMonitor<ImportExportConfiguration>>();
            configuration.CurrentValue.Returns(new ImportExportConfiguration
            {
                JwtPublicCertificates = [certificatePath]
            });

            await using var db = new SqliteBlogEngineContext("Data Source=:memory:");
            await db.Database.OpenConnectionAsync();
            await db.Database.EnsureCreatedAsync();
            var blog = new BlogDb { UniqueId = Guid.NewGuid(), Title = "Original blog" };
            db.Blogs.Add(blog);
            await db.SaveChangesAsync();

            var provider = new StaticBlogIdProvider(blog.UniqueId);
            var repository = new BlogEngineImportExportRepository(db, provider);
            var document = new BlogExportModel { IsFullExport = true, Title = "Imported blog" }.AsJson();
            var algorithm = new RS256Algorithm(trustedSigner ? trustedCertificate : otherCertificate);
            var encoder = new JwtEncoder(algorithm, new JsonNetSerializer(), new JwtBase64UrlEncoder());
            await using var token = new MemoryStream(Encoding.UTF8.GetBytes(encoder.Encode(document, (string)null!)));
            var httpContext = new DefaultHttpContext();
            var page = new ImportModel(new BlogEngineMgmtRepository(db, provider), repository, configuration)
            {
                PageContext = new PageContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>()),
                FormType = "jwtFile",
                JwtDocumentFile = new FormFile(token, 0, token.Length, "JwtDocumentFile", "export.jwt")
            };

            var result = await page.OnPostAsync();

            if (trustedSigner)
                result.Should().BeOfType<RedirectResult>();
            else
            {
                result.Should().BeOfType<PageResult>();
                page.TempData["StatusMessage"].Should().Be("The JWT signature is invalid.");
            }

            var title = await db.Blogs.AsNoTracking().Select(entity => entity.Title).SingleAsync();
            title.Should().Be(trustedSigner ? "Imported blog" : "Original blog");
        }
        finally
        {
            File.Delete(certificatePath);
        }
    }

    private static X509Certificate2 CreateSigningCertificate(RSA key) =>
        new CertificateRequest("CN=Import test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
}
