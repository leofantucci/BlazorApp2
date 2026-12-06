(() => {
    const fallback = (event) => {
        const image = event.target;
        if (!(image instanceof HTMLImageElement)) return;
        const fallbackUrl = image.dataset.imageFallback;
        if (!fallbackUrl || image.dataset.fallbackApplied === "true") return;
        image.dataset.fallbackApplied = "true";
        image.src = fallbackUrl;
    };
    document.addEventListener("error", fallback, true);
})();
