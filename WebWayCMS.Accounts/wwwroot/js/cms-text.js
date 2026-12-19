// Script texts in the admin's language: window.WebWayText(key, ...args) returns the translation of an English text
// (the key) with {0}, {1}… replaced by the arguments, or the English text itself. The layout (_LayoutAdmin,
// _IdentityLayout) renders the translations as JSON in <html data-cms-text>, so no inline script is needed; an
// English admin renders none. Loaded before every other admin or account script.
(function () {
    'use strict';

    let texts = null;

    function load() {
        if (texts === null) {
            try {
                texts = JSON.parse(document.documentElement.dataset.cmsText || '{}') || {};
            } catch (e) {
                texts = {};
            }
        }
        return texts;
    }

    window.WebWayText = function (key) {
        const args = Array.prototype.slice.call(arguments, 1);
        const all = load();
        const format = Object.prototype.hasOwnProperty.call(all, key) ? all[key] : key;
        return format.replace(/\{(\d)\}/g, function (placeholder, index) {
            return index < args.length ? String(args[index]) : placeholder;
        });
    };
})();
