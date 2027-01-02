using JWT;
using JWT.Algorithms;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using OnkelMato.BlogEngine.Core.Configuration;
using OnkelMato.BlogEngine.Core.Repository;
using OnkelMato.BlogEngine.Core.Repository.Model;
using HashAlgorithmName = System.Security.Cryptography.HashAlgorithmName;
using JwtHeaderDocument = System.Text.Json.JsonDocument;

namespace OnkelMato.BlogEngine.Pages;

public class ImportModel(
    BlogEngineMgmtRepository mgmtRepository,
    BlogEngineImportExportRepository importExportRepository,
    IOptionsMonitor<ImportExportConfiguration> imexConfiguration) : PageModel
{

    [BindProperty(SupportsGet = true)]
    public string? FormType { get; set; }

    public bool ValidateCertificates => imexConfiguration.CurrentValue.ValidateCertificates;

    #region Json Text and File Import

    public bool UseJsonTextInput => imexConfiguration.CurrentValue.EnableJsonStringImport;

    // Textarea supports direct json input
    [BindProperty]
    [Display(Name = "Json with Data")]
    public string? JsonDocument { get; set; }

    [BindProperty]
    [Display(Name = "Signature for Json")]
    public string? Signature { get; set; }

    public bool UseJsonFileInput = imexConfiguration.CurrentValue.EnableJsonFileImport;

    // File upload supports json file input
    [BindProperty]
    [Display(Name = "Json with Data")]
    public IFormFile? JsonDocumentFile { get; set; } = null!;

    [BindProperty]
    [Display(Name = "Signature for Json")]
    public IFormFile? SignatureFile { get; set; } = null!;

    #endregion

    #region  Sync from remote blog

    public bool UseSyncInput => imexConfiguration.CurrentValue.EnableBlogImportSync;

    [BindProperty(SupportsGet = true)]
    [Display(Name = "Remote Blog Url")]
    public string RemoteSyncUrl { get; set; } = "https://";

    [BindProperty]
    [Display(Name = "Clear Blog before Sync")]
    public bool ClearBlogBeforeSync { get; set; } = true;

    #endregion

    #region JwtImport

    public bool UseJwtInput => imexConfiguration.CurrentValue.EnableJwtImport;

    // File upload supports json file input
    [BindProperty]
    [Display(Name = "JWT Export")]
    public IFormFile? JwtDocumentFile { get; set; } = null!;

    public string? SignaturePublicKeys => string.Join(",", imexConfiguration.CurrentValue.JwtPublicCertificates);

    [BindProperty(SupportsGet = true)]
    [Display(Name = "Import as new Blog")]
    public bool ImportAsNewBlog { get; set; }

    #endregion

    public async Task<IActionResult> OnGetAsync()
    {
        ModelState.Clear();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        // todo: change this to just load the blog document (json)
        // implement sth line a strategy pattern here. Single class strategy? Or just methods?
        // after json was loaded the procedure is the same (maybe except the clear blog)
        
        var importModelJson = string.Empty;
        var clearBlog = false;

        switch (FormType)
        {
            // this is the typical pattern for a strategy pattern. Could be refactored to strategy classes later.
            case "sync":
                importModelJson = await ImportJsonFromUrl(RemoteSyncUrl);
                if (importModelJson == null)
                    return Page();
                clearBlog = ClearBlogBeforeSync;
                break;
            case "jwtFile":
                {
                    using var stream = new MemoryStream();
                    await JwtDocumentFile!.CopyToAsync(stream);
                    stream.Position = 0;
                    var jwt = await new StreamReader(stream).ReadToEndAsync();

                    importModelJson = ImportJsonFromJwt(jwt);
                    if (importModelJson is null)
                        return Page();
                    break;
                }
            // this is why I don't link to many language features. It makes reading complex when you are new to the code (and the syntactic sugar)
            case "jsonText" when ValidateCertificates && !SignatureIsValid(JsonDocument, Signature):
                ModelState.AddModelError(nameof(Signature), "Signature is invalid.");
                return Page();
            case "jsonText":
                importModelJson = JsonDocument;
                break;
            case "jsonFile":
                {
                    using var stream = new MemoryStream();
                    await JsonDocumentFile!.CopyToAsync(stream);
                    stream.Position = 0;
                    var jsonDocumentTemp = await new StreamReader(stream).ReadToEndAsync();

                    if (ValidateCertificates)
                    {
                        using var stream2 = new MemoryStream();
                        await SignatureFile!.CopyToAsync(stream2);
                        stream2.Position = 0;
                        var signatureTemp = await new StreamReader(stream2).ReadToEndAsync();

                        if (!SignatureIsValid(jsonDocumentTemp, signatureTemp))
                        {
                            TempData["StatusMessage"] = "Signature is invalid.";
                            return Page();
                        }
                    }

                    importModelJson = jsonDocumentTemp;
                    break;
                }
            default:
                throw new Exception($"Form Type {FormType} not defined");
        }

        BlogExportModel importModel;
        try
        {
            importModel = JsonSerializer.Deserialize<BlogExportModel>(importModelJson ?? string.Empty)
                ?? throw new JsonException("Import document is empty.");
            if (importModel.Posts is null || importModel.PostImages is null ||
                importModel.Posts.Any(post => post is null) || importModel.PostImages.Any(image => image is null))
                throw new JsonException("Posts and images must be arrays of import records.");
        }
        catch (JsonException e)
        {
            TempData["StatusMessage"] = "Import failed. Cannot deserialize blog export data. Error: " + e.Message;
            return Page();
        }

        if (ImportAsNewBlog)
        {
            var blogImportId = await mgmtRepository.DoImportAsNewBlog(importModel);
            return Redirect("/?blogId=" + blogImportId);
        }

        if (clearBlog)
            await importExportRepository.ReplaceBlogAsync(importModel);
        else
            await importExportRepository.DoImportBlog(importModel);

        return Redirect("/");

    }

    private string? ImportJsonFromJwt(string token)
    {
        try
        {
            var parts = new JwtParts(token);
            var base64Url = new JwtBase64UrlEncoder();
            using var header = JwtHeaderDocument.Parse(base64Url.Decode(parts.Header));
            if (header.RootElement.ValueKind != JsonValueKind.Object ||
                !header.RootElement.TryGetProperty("alg", out var algorithm) ||
                algorithm.ValueKind != JsonValueKind.String ||
                !algorithm.ValueEquals("RS256"))
            {
                TempData["StatusMessage"] = "The JWT must use RS256.";
                return null;
            }

            // Existing exports contain a JSON string payload, so verify the signed bytes before reading it.
            var signedBytes = Encoding.ASCII.GetBytes(parts.Header + "." + parts.Payload);
            var signature = base64Url.Decode(parts.Signature);
            foreach (var certificateFile in imexConfiguration.CurrentValue.JwtPublicCertificates)
            {
                using var certificate = X509CertificateLoader.LoadCertificateFromFile(certificateFile);
                using var publicKey = certificate.GetRSAPublicKey();
                if (publicKey is null || publicKey.KeySize < 2048)
                    continue;

                var verifier = new RS256Algorithm(publicKey);
                if (verifier.Verify(signedBytes, signature))
                {
                    return JsonSerializer.Deserialize<string>(base64Url.Decode(parts.Payload))
                        ?? throw new JsonException("Missing export document.");
                }
            }

            TempData["StatusMessage"] = "The JWT signature is invalid.";
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or JsonException)
        {
            TempData["StatusMessage"] = "The JWT export document is invalid.";
        }

        return null;
    }

    /// <summary>
    /// Imports the JSON from a remote URL.
    /// </summary>
    /// <param name="remoteSyncUrl">The remote URL to import JSON from.</param>
    /// <returns>The imported JSON as a string.</returns>
    private async Task<string?> ImportJsonFromUrl(string remoteSyncUrl)
    {
        // todo change to ModelResult return value
        // todo add secret validation
        try
        {
            using var client = new HttpClient();
            using var response = await client.GetAsync(
                remoteSyncUrl.TrimEnd('/') + "/Export?formType=jsonSync&secret=" + imexConfiguration.CurrentValue.BlogSyncSecret,
                HttpContext.RequestAborted);
            response.EnsureSuccessStatusCode();
            var responseBody = await response.Content.ReadAsStringAsync(HttpContext.RequestAborted);
            return responseBody;
        }
        catch (Exception ex)
        {
            TempData["StatusMessage"] = $"Cannot sync blog from {RemoteSyncUrl}. Error: {ex.Message}";
            return null;
        }
    }


    private bool SignatureIsValid(string? jsonDocument, string? signature)
    {
        var result = false;
        foreach (var certificate in imexConfiguration.CurrentValue.JwtPublicCertificates)
        {
            var cert = X509CertificateLoader.LoadCertificateFromFile(certificate);
            if (Verify(JsonDocument!, Signature!, cert))
                result = true;
        }

        return result;
    }

    private static bool Verify(string data, string signature, X509Certificate2 serverCert)
    {
        try
        {
            using var publicKey = serverCert.GetRSAPublicKey();
            var dataByteArray = Encoding.UTF8.GetBytes(data);
            var signatureByteArray = Convert.FromBase64String(signature);

            return publicKey!.VerifyData(
                data: dataByteArray,
                signature: signatureByteArray,
                hashAlgorithm: HashAlgorithmName.SHA256,
                padding: RSASignaturePadding.Pkcs1);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
