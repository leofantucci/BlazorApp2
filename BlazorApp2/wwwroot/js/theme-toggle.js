(function () {
    const storageKey = "infinity-theme";
    const root = document.documentElement;

    function currentTheme() {
        return root.getAttribute("data-theme") === "light" ? "light" : "dark";
    }

    function syncThemeControl() {
        const light = currentTheme() === "light";
        const icon = document.getElementById("themeIcon");
        const label = document.getElementById("themeLabel");
        const button = document.getElementById("themeToggle");
        if (icon) icon.className = `bi ${light ? "bi-moon-stars-fill" : "bi-sun-fill"} theme-toggle-icon`;
        if (label) label.textContent = light ? "Ativar modo escuro" : "Ativar modo claro";
        if (button) button.setAttribute("aria-pressed", String(light));
    }

    function setTheme(theme) {
        const next = theme === "light" ? "light" : "dark";
        root.setAttribute("data-theme", next);
        try { localStorage.setItem(storageKey, next); } catch { /* armazenamento indisponível */ }
        syncThemeControl();
    }

    document.addEventListener("click", function (event) {
        const button = event.target.closest("#themeToggle");
        if (!button) return;
        setTheme(currentTheme() === "dark" ? "light" : "dark");
    });

    document.addEventListener("DOMContentLoaded", syncThemeControl);
    window.addEventListener("pageshow", syncThemeControl);
    syncThemeControl();
})();
