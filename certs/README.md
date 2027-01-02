# Certificates

The certificates and keys in this directory are development examples. Do not use the private key for production.

Blog Engine uses X.509 certificates here to verify **content signatures** on imports. These are separate from HTTPS/TLS certificates used to secure a web connection. See [Import, export, and signing certificates](https://github.com/OnkelMato/BlogEngine/wiki/Import-Export-Concept) for generation, configuration, and transfer flows.

`SignExport.ps1` signs the exact UTF-8 bytes of a JSON file and writes a base64 signature beside it as `<file>.sig`.
