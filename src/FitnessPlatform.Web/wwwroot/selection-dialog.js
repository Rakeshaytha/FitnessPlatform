const registered = new WeakSet();

export function show(dialog) {
    if (!registered.has(dialog)) {
        dialog.addEventListener("cancel", event => {
            event.preventDefault();
            dialog.querySelector(":scope > .rep-ui-panel > .rep-ui-footer > [data-dialog-cancel]").click();
        });
        dialog.addEventListener("keydown", event => {
            if (event.key === "Enter" && event.target instanceof HTMLInputElement &&
                event.target.type === "search") event.preventDefault();
        });
        registered.add(dialog);
    }
    if (!dialog.open) dialog.showModal();
}

export function close(dialog) {
    if (dialog.open) dialog.close();
}

export function checkFields(dialog) {
    return [...dialog.querySelectorAll("input, select, textarea")]
        .filter(field => field.closest("dialog") === dialog)
        .every(field => field.reportValidity());
}
