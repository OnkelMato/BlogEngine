# Markdown in posts

Post previews and bodies are rendered with Markdig through the shared Markdown pipeline. The Web project registers the GitHub Gist extension in that pipeline.

## Embed one file from a GitHub Gist

Add a standalone directive on its own line. The Gist ID and filename are required. Add `user=<username>` when you want the embed URL to include the Gist owner's username:

```markdown
:::gist 0123456789abcdef0123456789abcdef user=octocat file=example.cs :::
```

For compatibility, the username can also be included as `username/Gist-ID`. Quote filenames that contain spaces:

```markdown
:::gist 0123456789abcdef0123456789abcdef file="example with spaces.cs" :::
```

The Web project renders this directive as GitHub's Gist embed script for the selected file. The browser loads the embed from `gist.github.com`; the file parameter follows GitHub's documented `?file=FILENAME` format. Only public Gists can be embedded for all visitors. The viewer's browser must be able to reach GitHub.

The REST API and MCP continue to store and return the Markdown source unchanged. RSS uses the same Markdown pipeline, but feed readers commonly remove or ignore scripts, so Gist embeds are intended for the website pages.
