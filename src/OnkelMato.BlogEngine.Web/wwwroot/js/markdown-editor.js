(function (root, factory) {
    const api = factory();
    if (typeof module === "object" && module.exports) module.exports = api;
    if (root.document) api.initialize(root.document, root.fetch.bind(root));
})(typeof globalThis !== "undefined" ? globalThis : this, function () {
    "use strict";

    function transform(markdown, start, end, command, value) {
        const source = markdown || "";
        const selected = source.slice(start, end);
        const replacement = selected || "text";
        let insertion;
        let selectionStart;
        let selectionEnd;

        switch (command) {
            case "heading":
            case "unordered-list":
            case "ordered-list":
            case "quote": {
                const prefix = command === "heading" ? "## " :
                    command === "unordered-list" ? "- " :
                    command === "ordered-list" ? "1. " : "> ";
                const lines = (selected || "text").split("\n");
                insertion = lines.map(line => prefix + line).join("\n");
                selectionStart = start;
                selectionEnd = start + insertion.length;
                break;
            }
            case "bold":
            case "italic":
            case "code": {
                const fence = command === "bold" ? "**" : command === "italic" ? "*" :
                    (selected.includes("\n") ? "```\n" : "`");
                const closing = command === "code" && selected.includes("\n") ? "\n```" : fence;
                insertion = fence + replacement + closing;
                selectionStart = start + fence.length;
                selectionEnd = selectionStart + replacement.length;
                break;
            }
            case "link": {
                const url = "https://example.com";
                insertion = "[" + replacement + "](" + url + ")";
                selectionStart = start + replacement.length + 3;
                selectionEnd = selectionStart + url.length;
                break;
            }
            case "image": {
                const altText = (value.altText || "").replace(/\s+/g, " ").trim().replace(/[\\\[\]`*_~<&]/g, "\\$&");
                insertion = "![" + altText + "](" + value.url + ")";
                selectionStart = start + insertion.length;
                selectionEnd = selectionStart;
                break;
            }
            case "gist":
                insertion = value || ":::gist <gist-id> user=<username> file=<filename> :::";
                selectionStart = start + insertion.length;
                selectionEnd = selectionStart;
                break;
            default:
                return { markdown: source, start, end };
        }

        return {
            markdown: source.slice(0, start) + insertion + source.slice(end),
            start: selectionStart,
            end: selectionEnd
        };
    }

    function isGistScript(url) {
        try {
            const parsed = new URL(url, "https://invalid.local");
            return parsed.protocol === "https:" && parsed.hostname === "gist.github.com" &&
                parsed.pathname.endsWith(".js");
        } catch {
            return false;
        }
    }

    function buildGistDirective(user, gistId, file) {
        const normalizedUser = (user || "").trim();
        const normalizedId = (gistId || "").trim();
        const normalizedFile = (file || "").trim();
        if (!/^[A-Za-z0-9]+$/.test(normalizedId) ||
            (normalizedUser && !/^[A-Za-z0-9-]+$/.test(normalizedUser)) ||
            !normalizedFile || /[\r\n"<>]/.test(normalizedFile)) return null;

        const userPart = normalizedUser ? "user=" + normalizedUser + " " : "";
        return ":::gist " + normalizedId + " " + userPart + "file=\"" + normalizedFile + "\" :::";
    }

    function insertAtSelection(input, command, value, start, end) {
        const result = transform(input.value, start, end, command, value);
        if (result.markdown === input.value) return;
        input.value = result.markdown;
        input.focus();
        input.setSelectionRange(result.start, result.end);
        input.dispatchEvent(new Event("input", { bubbles: true }));
    }

    function mountGistEmbeds(container) {
        container.querySelectorAll("script[src]").forEach(script => {
            const url = script.getAttribute("src");
            if (!isGistScript(url)) {
                script.remove();
                return;
            }

            const frame = container.ownerDocument.createElement("iframe");
            frame.className = "github-gist-preview";
            frame.title = "GitHub Gist preview";
            frame.loading = "lazy";
            frame.referrerPolicy = "no-referrer";
            frame.setAttribute("sandbox", "allow-scripts");
            const escapedUrl = url.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
            frame.srcdoc = "<!doctype html><html><head><meta charset=\"utf-8\"></head><body><script src=\"" + escapedUrl + "\"></script></body></html>";
            script.replaceWith(frame);
        });
    }

    function initialize(document, fetcher) {
        const imageDialog = document.querySelector("[data-markdown-image-dialog]");
        let imageSelection;
        if (imageDialog) {
            imageDialog.querySelector("[data-markdown-image-cancel]").addEventListener("click", () => imageDialog.close());
            imageDialog.addEventListener("close", () => {
                if (!imageDialog.open) imageSelection = null;
            });
            imageDialog.addEventListener("click", event => {
                const option = event.target.closest("[data-image-option]");
                if (!option || !imageSelection) return;

                const { input, start, end } = imageSelection;
                const url = option.querySelector("img").getAttribute("src");
                imageDialog.close();
                insertAtSelection(input, "image", { url, altText: option.dataset.imageAlt }, start, end);
            });
        }

        document.querySelectorAll("[data-markdown-editor]").forEach(editor => {
            const input = editor.querySelector("[data-markdown-input]");
            const preview = editor.querySelector(".markdown-preview-content");
            const previewPanel = editor.querySelector("[data-markdown-preview]");
            const previewUrl = editor.dataset.previewUrl;
            if (!input || !preview || !previewPanel || !previewUrl) return;

            const imageButton = editor.querySelector("[data-markdown-image-open]");
            if (imageButton && imageDialog) {
                imageButton.addEventListener("click", () => {
                    imageSelection = { input, start: input.selectionStart, end: input.selectionEnd };
                    imageButton.focus({ preventScroll: true });
                    imageDialog.showModal();
                });
            }

            const sourceElements = editor.querySelectorAll("[data-markdown-source]");
            editor.querySelectorAll("[data-markdown-tab-target]").forEach(tab => {
                tab.addEventListener("click", () => {
                    const showPreview = tab.dataset.markdownTabTarget === "preview";
                    sourceElements.forEach(element => { element.hidden = showPreview; });
                    previewPanel.hidden = !showPreview;
                    editor.querySelectorAll("[data-markdown-tab-target]").forEach(otherTab => {
                        const selected = otherTab === tab;
                        otherTab.setAttribute("aria-pressed", String(selected));
                        otherTab.classList.toggle("active", selected);
                    });
                });
            });

            const gistDialog = editor.querySelector("[data-gist-dialog]");
            let gistSelection = null;
            if (gistDialog) {
                const userField = gistDialog.querySelector("[data-gist-user]");
                const idField = gistDialog.querySelector("[data-gist-id]");
                const fileField = gistDialog.querySelector("[data-gist-file]");
                const error = gistDialog.querySelector("[data-gist-error]");
                const openGistDialog = () => {
                    gistSelection = { start: input.selectionStart, end: input.selectionEnd };
                    userField.value = editor.dataset.gistDefaultUser || "";
                    idField.value = editor.dataset.gistDefaultId || "";
                    fileField.value = "";
                    error.hidden = true;
                    error.textContent = "";
                    gistDialog.showModal();
                    (idField.value ? fileField : idField).focus();
                };
                editor.querySelectorAll("[data-markdown-command]").forEach(button => {
                    if (button.dataset.markdownCommand === "gist")
                        button.addEventListener("click", openGistDialog);
                });
                gistDialog.querySelector("[data-gist-cancel]").addEventListener("click", () => gistDialog.close());
                gistDialog.querySelector("[data-gist-insert]").addEventListener("click", () => {
                    const directive = buildGistDirective(userField.value, idField.value, fileField.value);
                    if (!directive) {
                        error.textContent = "Enter a valid Gist ID and filename. Usernames may contain letters, numbers, and hyphens.";
                        error.hidden = false;
                        (idField.value.trim() ? fileField : idField).focus();
                        return;
                    }
                    gistDialog.close();
                    if (gistSelection)
                        insertAtSelection(input, "gist", directive, gistSelection.start, gistSelection.end);
                });
            }

            let timer;
            let revision = 0;
            let activeRequest;

            const updatePreview = async () => {
                const currentRevision = ++revision;
                if (activeRequest) activeRequest.abort();
                activeRequest = new AbortController();
                const token = editor.closest("form")?.querySelector('input[name="__RequestVerificationToken"]')?.value;
                try {
                    const response = await fetcher(previewUrl, {
                        method: "POST",
                        headers: {
                            "Content-Type": "application/json",
                            ...(token ? { "RequestVerificationToken": token } : {})
                        },
                        body: JSON.stringify({ markdown: input.value }),
                        signal: activeRequest.signal
                    });
                    if (!response.ok) throw new Error("Preview unavailable");
                    const html = await response.text();
                    if (currentRevision !== revision) return;
                    const rendered = new DOMParser().parseFromString(html, "text/html");
                    preview.replaceChildren(...Array.from(rendered.body.childNodes, node => document.importNode(node, true)));
                    mountGistEmbeds(preview);
                } catch (error) {
                    if (error.name !== "AbortError" && currentRevision === revision)
                        preview.textContent = "Preview could not be loaded.";
                }
            };

            input.addEventListener("input", () => {
                clearTimeout(timer);
                timer = setTimeout(updatePreview, 250);
            });

            editor.querySelectorAll("[data-markdown-command]").forEach(button => {
                button.addEventListener("mousedown", event => event.preventDefault());
                button.addEventListener("click", () => {
                    const command = button.dataset.markdownCommand;
                    if (command === "gist") return;
                    let value;
                    insertAtSelection(input, command, value, input.selectionStart, input.selectionEnd);
                });
            });

            updatePreview();
        });
    }

    return { transform, isGistScript, buildGistDirective, initialize };
});
