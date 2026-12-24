# Import, export, and signing certificates

Import and export move a `BlogExportModel` between Blog Engine instances. A full export contains blog metadata, posts, tags, and image data. A partial export contains one or more posts or images. Image bytes are represented as base64 in JSON. Post and image IDs are preserved so an import can update matching records.

The import code upserts records by ID. A full import updates the blog title and description, then imports the posts and images in the document; it does not delete records missing from the export. The export model does not include custom CSS. For a deliberate replacement sync, the UI's **Clear Blog before Sync** option removes current posts and images before importing.

## Shipped settings

The effective defaults below come from `src/OnkelMato.BlogEngine.Web/appsettings.json`. Values in `appsettings.Development.json` or environment variables can override them.

| Setting | Shipped value | Purpose |
| --- | --- | --- |
| `ImportExport:ValidateCertificates` | `true` | Require signatures for JSON imports; also controls TLS verification in the remote push client |
| `ImportExport:JwtPublicCertificates` | `[]` | Trusted public certificates for JWT import and JSON signature verification |
| `ImportExport:JwtPrivateCertificates` | `[]` | Private signing keys used for JWT export |
| `ImportExport:EnableJwtImport` | `true` | Show the JWT import option; verification still requires a configured public certificate |
| `ImportExport:EnableJwtExport` | `false` | Allow JWT export |
| `ImportExport:EnableJsonFileImport` | `false` | Allow JSON file import in the UI |
| `ImportExport:EnableJsonStringImport` | `false` | Allow JSON text import in the UI and JSON imports through REST/MCP |
| `ImportExport:EnableJsonExport` | `false` | Allow unsigned JSON export in the UI and REST/MCP |
| `ImportExport:EnableSyncToRemote` | `false` | Allow the UI to push a signed JWT to another instance |
| `ImportExport:EnableBlogExportSync` | `false` | Allow a remote instance to fetch a JSON export using the shared secret |
| `ImportExport:EnableBlogImportSync` | `false` | Show the UI's remote-pull sync option |
| `ImportExport:BlogSyncSecret` | empty | Shared secret used by remote-pull export requests |

The app has no built-in user login. The UI import and export pages are controlled by `ImportExport` settings; `Blog:AllowAdministration` does not provide authentication for those pages. REST and MCP import/export calls additionally require `AllowAdministration=true`. Treat every enabled import/export path as accessible to clients that can reach the instance, and rely on certificate validation and network controls.

## UI workflows

The admin overview links to the import and export pages. Direct editing of posts and images is controlled by `Blog:AllowAdministration`; import and export options are separately controlled by the settings above.

### JSON export and import

The UI can export a full blog, all posts, all images, or one post or image. JSON export downloads the data document; it does **not** create a signature file. When the receiving instance has `ValidateCertificates=true`, sign the JSON separately and provide the `.sig` file with the JSON during import. The UI can import JSON from text or from files when their respective settings are enabled.

The UI's signed JSON text import validates the exact JSON text with the configured public certificates. The current JSON file import handler invokes the same validator using bound text fields rather than the file contents, so signed JSON file imports may fail validation. Use signed JSON text import or the REST/MCP JSON import interface when certificate validation is required.

### JWT export and import

JWT export serializes the JSON export as a string payload and signs the JWT with RS256 using the selected private key. JWT import verifies the token's RS256 signature against the configured public certificates. JWT signature verification is required by that import path even if `ValidateCertificates` is false.

### Push and pull sync

- **Push (`EnableSyncToRemote`)**: the source exports a JWT and uploads it to the target's import page. The source needs a matching private key; the target needs the corresponding public certificate and JWT import enabled.
- **Pull (`EnableBlogImportSync` and `EnableBlogExportSync`)**: the importing instance requests `/Export?formType=jsonSync&secret=...` from the source. The source checks the shared secret and returns JSON. The UI can optionally clear existing posts and images before importing.

The current pull implementation accepts any TLS server certificate for the remote request, regardless of `ValidateCertificates`. The shared secret is also sent in the URL query string. Use pull sync only between trusted instances on a protected network; do not treat it as a secure public internet transfer.

## REST and MCP import/export

REST uses `GET /api/blogs/{blogId}/admin/export` and `POST /api/blogs/{blogId}/admin/import`. MCP provides `export_blog` and `import_blog` tools with a required `blogId` argument. These operations require `Blog:AllowAdministration=true` and respect `EnableJsonExport` or `EnableJsonStringImport`.

The REST import body wraps the JSON document as a string:

```json
{
  "document": "{\"Title\":\"Example\",\"Description\":\"Example blog\",\"IsFullExport\":true,\"Posts\":[],\"PostImages\":[]}",
  "signature": "base64-rsa-signature"
}
```

When `ValidateCertificates=true`, the receiver verifies `signature` against each certificate in `JwtPublicCertificates`. The signature is RSA SHA-256 with PKCS#1 v1.5 padding over the exact UTF-8 bytes of the `document` string. Whitespace or line ending changes to that string invalidate the signature. When validation is disabled, the signature may be omitted.

MCP `import_blog` takes `blogId`, `document`, and `signature` as tool arguments. `export_blog` returns the JSON-compatible export object; it does not sign it.

## Signing certificate setup

These are **content-signing certificates**, not HTTPS/TLS certificates. The receiving instance trusts a signer because its public certificate is explicitly listed in `JwtPublicCertificates`; a public CA chain is not required for this trust model.

Create an RSA private key and a self-signed X.509 certificate for the matching public key:

```sh
openssl genrsa -out blog-export.key 3072
openssl req -new -x509 \
  -key blog-export.key \
  -out blog-export.crt \
  -days 3650 \
  -subj "/CN=Blog Engine export signer"
```

Keep `blog-export.key` only on the trusted signing/export system. Copy `blog-export.crt` to each receiving instance and configure it there. For JWT export, keep the public certificate and private key at the same array index:

```json
{
  "ImportExport": {
    "JwtPublicCertificates": ["/run/secrets/blog-export.crt"],
    "JwtPrivateCertificates": ["/run/secrets/blog-export.key"]
  }
}
```

For container deployments, mount the certificate and private key as secrets or read-only files, then use environment variables such as:

```sh
-e ImportExport__JwtPublicCertificates__0=/run/secrets/blog-export.crt \
-e ImportExport__JwtPrivateCertificates__0=/run/secrets/blog-export.key
```

Do not commit private keys or place them in a public image. The repository includes sample signing key material under `src/OnkelMato.BlogEngine.Signing`; it is for development examples only and must not be used for production signing.

### Sign a JSON export

The PowerShell helper reads the JSON as raw text and writes a base64 signature to `<file>.sig`:

```powershell
.\certs\SignExport.ps1 `
  -certpath .\blog-export.crt `
  -certkeypath .\blog-export.key `
  -path .\blog-export.json
```

Transfer the JSON and its `.sig` file to the receiver without editing either. The receiver verifies the signature before deserializing and applying the import.

The signing utility project is also available at `src/OnkelMato.BlogEngine.Signing`; run it with `--help` for its command options.

## Transfer flows

### Signed JSON

```mermaid
sequenceDiagram
    participant Source as Source or staging instance
    participant Signer as Trusted signer
    participant Target as Target instance
    Source->>Source: Export JSON
    Source->>Signer: Transfer exact JSON file
    Signer->>Signer: Sign UTF-8 JSON with RSA SHA-256
    Signer->>Target: Transfer JSON and .sig
    Target->>Target: Verify using configured public certificate
    Target->>Target: Deserialize and upsert by IDs
```

### Signed JWT push

```mermaid
sequenceDiagram
    participant Source as Source instance
    participant Target as Target instance
    Source->>Source: Serialize export as JSON string
    Source->>Source: Sign JWT with RS256 private key
    Source->>Target: Upload JWT to import page
    Target->>Target: Verify RS256 using configured public certificate
    Target->>Target: Decode JSON and import
```

For more background on the data shape, see [BlogExportModel.cs](../src/OnkelMato.BlogEngine.Core/Repository/Model/BlogExportModel.cs). The example signing script is [SignExport.ps1](../certs/SignExport.ps1).
