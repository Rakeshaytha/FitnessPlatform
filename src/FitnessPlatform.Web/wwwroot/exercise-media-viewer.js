const viewers = new WeakSet();

export function show(dialog) {
    if (!viewers.has(dialog)) {
        dialog.addEventListener("cancel", event => {
            event.preventDefault();
            dialog.querySelector("[data-media-close]").click();
        });
        viewers.add(dialog);
    }
    if (!dialog.open) dialog.showModal();
}

export function close(dialog) {
    if (dialog.open) dialog.close();
}
