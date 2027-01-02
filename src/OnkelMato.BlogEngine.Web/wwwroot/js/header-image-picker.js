(() => {
    const picker = document.querySelector("[data-header-image-picker]");
    const dialog = picker.querySelector("dialog");
    const openButton = picker.querySelector("[data-header-image-open]");
    const value = picker.querySelector("[data-header-image-value]");
    const preview = picker.querySelector("[data-header-image-preview]");
    const name = picker.querySelector("[data-header-image-name]");

    openButton.addEventListener("click", () => {
        openButton.focus({ preventScroll: true });
        dialog.showModal();
        dialog.querySelector('[aria-current="true"]')?.focus();
    });

    dialog.querySelector("[data-header-image-cancel]").addEventListener("click", () => dialog.close());

    dialog.addEventListener("click", event => {
        const option = event.target.closest("[data-header-image-option]");
        if (!option) {
            return;
        }

        value.value = option.dataset.headerImageOption;
        const tileImage = option.querySelector("img");
        preview.hidden = !tileImage;
        if (tileImage) {
            preview.src = tileImage.src;
            name.textContent = option.querySelector("span").textContent;
        } else {
            preview.removeAttribute("src");
            name.textContent = "No header image selected";
        }

        dialog.querySelector('[aria-current="true"]')?.removeAttribute("aria-current");
        option.setAttribute("aria-current", "true");
        dialog.close();
    });
})();
