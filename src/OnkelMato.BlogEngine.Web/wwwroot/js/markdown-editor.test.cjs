const assert = require("node:assert/strict");
const test = require("node:test");
const { transform, isGistScript, buildGistDirective, initialize } = require("./markdown-editor.js");

test("toolbar actions wrap the selected Markdown and preserve surrounding text", () => {
    const source = "before selected after";
    const start = source.indexOf("selected");
    const end = start + "selected".length;

    assert.deepEqual(transform(source, start, end, "bold"), {
        markdown: "before **selected** after",
        start: start + 2,
        end: end + 2
    });
    assert.equal(transform(source, start, end, "italic").markdown, "before *selected* after");
    assert.equal(transform(source, start, end, "link").markdown, "before [selected](https://example.com) after");
    assert.equal(transform(source, start, end, "code").markdown, "before `selected` after");
});

test("block formatting and Gist toolbar action insert Markdown", () => {
    assert.equal(transform("first\nsecond", 0, 12, "heading").markdown, "## first\n## second");
    assert.equal(transform("first\nsecond", 0, 12, "unordered-list").markdown, "- first\n- second");
    assert.equal(transform("", 0, 0, "gist", ':::gist abc123 user=octocat file="hello world.js" :::').markdown,
        ':::gist abc123 user=octocat file="hello world.js" :::');
});

test("Gist dialog values become a valid custom Markdown directive", () => {
    assert.equal(buildGistDirective(" octocat ", " abc123 ", " hello world.js "),
        ':::gist abc123 user=octocat file="hello world.js" :::');
    assert.equal(buildGistDirective("", "abc123", "hello.js"),
        ':::gist abc123 file="hello.js" :::');
    assert.equal(buildGistDirective("bad/user", "abc123", "hello.js"), null);
    assert.equal(buildGistDirective("octocat", "", "hello.js"), null);
    assert.equal(buildGistDirective("octocat", "abc123", ""), null);
});

test("inserting an image escapes alt text and moves the caret past the image", () => {
    const url = "/Image?id=123";
    const insertion = "![Diagram \\[A\\] \\*detail\\*](" + url + ")";
    assert.deepEqual(transform("before selected after", 7, 15, "image", { url, altText: "Diagram [A]\n*detail*" }), {
        markdown: "before " + insertion + " after",
        start: 7 + insertion.length,
        end: 7 + insertion.length
    });
    assert.equal(transform("", 0, 0, "image", { url }).markdown, "![](" + url + ")");
});

test("preview Gist hydration accepts only HTTPS scripts from gist.github.com", () => {
    assert.equal(isGistScript("https://gist.github.com/octocat/abc123.js?file=main.js"), true);
    assert.equal(isGistScript("https://example.com/abc.js"), false);
    assert.equal(isGistScript("http://gist.github.com/abc.js"), false);
    assert.equal(isGistScript("https://gist.github.com.evil.example/abc.js"), false);
});

test("clicking a toolbar button updates the Markdown field and refreshes its preview", async () => {
    const listeners = {};
    const input = {
        value: "selected",
        selectionStart: 0,
        selectionEnd: 8,
        addEventListener: (name, handler) => { listeners[name] = handler; },
        focus() {},
        setSelectionRange(start, end) { this.selectionStart = start; this.selectionEnd = end; },
        dispatchEvent() { listeners.input(); }
    };
    const preview = {
        children: [],
        querySelectorAll: () => [],
        replaceChildren(...children) { this.children = children; }
    };
    const buttonListeners = {};
    const sourceTab = makeTab("source");
    const previewTab = makeTab("preview");
    const sourceElements = [{ hidden: false }, { hidden: false }];
    const previewPanel = { hidden: true };
    const boldButton = {
        dataset: { markdownCommand: "bold" },
        addEventListener: (name, handler) => { buttonListeners[name] = handler; }
    };
    const form = { querySelector: () => ({ value: "csrf-token" }) };
    const editor = {
        dataset: { previewUrl: "/PostAdmin/Edit?handler=MarkdownPreview" },
        querySelector(selector) {
            if (selector === "[data-markdown-input]") return input;
            if (selector === ".markdown-preview-content") return preview;
            if (selector === "[data-markdown-preview]") return previewPanel;
            return null;
        },
        querySelectorAll(selector) {
            if (selector === "[data-markdown-tab-target]") return [sourceTab, previewTab];
            if (selector === "[data-markdown-source]") return sourceElements;
            return [boldButton];
        },
        closest: () => form
    };
    const document = {
        querySelector: () => null,
        querySelectorAll: () => [editor],
        importNode: node => node
    };
    const oldParser = global.DOMParser;
    global.DOMParser = class {
        parseFromString(html) { return { body: { childNodes: [html] } }; }
    };

    const requests = [];
    const fetcher = async (_url, options) => {
        requests.push(options);
        const markdown = JSON.parse(options.body).markdown;
        const html = markdown.replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>");
        return { ok: true, text: async () => html };
    };

    try {
        initialize(document, fetcher);
        previewTab.listeners.click();
        assert.equal(previewPanel.hidden, false);
        assert.equal(sourceElements.every(element => element.hidden), true);
        sourceTab.listeners.click();
        assert.equal(previewPanel.hidden, true);
        assert.equal(sourceElements.every(element => !element.hidden), true);
        buttonListeners.click();
        await new Promise(resolve => setTimeout(resolve, 350));

        assert.equal(input.value, "**selected**");
        assert.match(preview.children.join(""), /<strong>selected<\/strong>/);
        assert.ok(requests.some(options => options.headers.RequestVerificationToken === "csrf-token"));
    } finally {
        global.DOMParser = oldParser;
    }
});

function makeTab(target) {
    const listeners = {};
    return {
        dataset: { markdownTabTarget: target },
        listeners,
        classList: { toggle() {} },
        addEventListener: (name, handler) => { listeners[name] = handler; },
        setAttribute() {}
    };
}
