(() => {
    const dialog = document.getElementById("post-image-dialog");
    const fullSizeImage = dialog.querySelector("img");
    const canOpenDialog = typeof dialog.showModal === "function";

    function registerImagePreview(link, image) {
        if (!canOpenDialog) {
            return;
        }

        link.setAttribute("aria-haspopup", "dialog");
        link.addEventListener("click", event => {
            if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
                return;
            }

            event.preventDefault();
            fullSizeImage.src = image?.currentSrc || link.href;
            fullSizeImage.alt = image?.alt ?? link.dataset.imagePreview;
            link.focus({ preventScroll: true });
            dialog.showModal();
        });
    }

    for (const image of document.querySelectorAll(".post-detail .markdown-content img[src]")) {
        if (!image.getAttribute("src")?.trim() || !/^https?:/.test(image.src)) {
            continue;
        }

        let link = image.closest("a");
        if (link) {
            // Keep author links that have a different destination or contain link text.
            if (link.href !== image.src || link.children.length !== 1 || link.textContent.trim()) {
                continue;
            }
        } else {
            link = document.createElement("a");
            link.href = image.src;
            image.before(link);
            link.append(image);
        }

        if (!image.alt.trim() && !link.hasAttribute("aria-label")) {
            link.setAttribute("aria-label", "Open image");
        }

        if (canOpenDialog) {
            link.classList.add("post-image-link");
        }

        registerImagePreview(link, image);
    }

    for (const link of document.querySelectorAll("a[data-image-preview]")) {
        registerImagePreview(link);
    }

    dialog.addEventListener("close", () => {
        if (!dialog.open) {
            fullSizeImage.removeAttribute("src");
        }
    });
})();
