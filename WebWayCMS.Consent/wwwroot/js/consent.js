// Cookie consent gate: reads the first-party consent cookie, shows the banner, activates tagged scripts and
// embeds once their category is allowed, and dispatches `cms:consent` on document. No inline scripts: CSP-safe.
(function () {
    'use strict';
    if (window.WebWayConsent) return;

    var DEFAULTS = { version: '1', cookieName: 'wwc_consent', cookies: [] };

    function readConfig() {
        var element = document.querySelector('[data-cms-consent-config]');
        if (!element) return null;
        try {
            var parsed = JSON.parse(element.getAttribute('data-cms-consent-config'));
            return parsed && parsed.version ? parsed : null;
        } catch (e) {
            return null;
        }
    }

    var config = readConfig() || DEFAULTS;
    var allowedAlways = 'necessary';

    function key(value) { return String(value || '').toLowerCase(); }

    function unique(categories) {
        var result = [];
        for (var i = 0; i < categories.length; i++) {
            var value = key(categories[i]);
            if (value && result.indexOf(value) < 0) result.push(value);
        }
        return result;
    }

    function withNecessary(categories) {
        var values = unique(categories || []);
        if (values.indexOf(allowedAlways) < 0) values.unshift(allowedAlways);
        return values;
    }

    function readCookie(name) {
        var prefix = name + '=';
        var parts = document.cookie ? document.cookie.split('; ') : [];
        for (var i = 0; i < parts.length; i++) {
            if (parts[i].indexOf(prefix) === 0) return parts[i].substring(prefix.length);
        }
        return null;
    }

    function writeCookie(name, value, maxAgeSeconds) {
        var cookie = name + '=' + value + '; Max-Age=' + maxAgeSeconds + '; Path=/; SameSite=Lax';
        if (window.location.protocol === 'https:') cookie += '; Secure';
        document.cookie = cookie;
    }

    function expireCookie(name) {
        var cookie = name + '=; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT; Path=/; SameSite=Lax';
        if (window.location.protocol === 'https:') cookie += '; Secure';
        document.cookie = cookie;
    }

    function readConsent() {
        var raw = readCookie(config.cookieName);
        if (!raw) return null;
        try {
            var parsed = JSON.parse(decodeURIComponent(raw));
            if (!parsed || String(parsed.version) !== String(config.version) || !Array.isArray(parsed.categories)) return null;
            return unique(parsed.categories);
        } catch (e) {
            return null;
        }
    }

    function saveConsent(categories) {
        var payload = encodeURIComponent(JSON.stringify({ version: String(config.version), categories: unique(categories) }));
        writeCookie(config.cookieName, payload, 60 * 60 * 24 * 365);
    }

    function declaredCookies() {
        return Array.isArray(config.cookies) ? config.cookies : [];
    }

    function deleteDisallowedCookies(allowed) {
        var declarations = declaredCookies();
        var existing = document.cookie ? document.cookie.split('; ') : [];
        var deleted = 0;
        for (var i = 0; i < existing.length; i++) {
            var separator = existing[i].indexOf('=');
            var name = separator >= 0 ? existing[i].substring(0, separator) : existing[i];
            if (!name) continue;
            for (var j = 0; j < declarations.length; j++) {
                var declaration = declarations[j];
                if (!declaration || !declaration.name) continue;
                var category = key(declaration.category);
                if (allowed.indexOf(category) >= 0) continue;
                var declared = declaration.name;
                var match = declared.charAt(declared.length - 1) === '*'
                    ? name.indexOf(declared.substring(0, declared.length - 1)) === 0
                    : name === declared;
                if (match) {
                    expireCookie(name);
                    deleted++;
                    break;
                }
            }
        }
        return deleted;
    }

    function activateScripts(allowed) {
        var scripts = document.querySelectorAll('script');
        var created = [];
        for (var i = 0; i < scripts.length; i++) {
            var original = scripts[i];
            if (key(original.getAttribute('type')) !== 'text/plain') continue;
            var category = key(original.getAttribute('data-consent-category'));
            if (!category || allowed.indexOf(category) < 0) continue;
            if (original.getAttribute('data-consent-activated')) continue;

            var replacement = document.createElement('script');
            for (var a = 0; a < original.attributes.length; a++) {
                var attribute = original.attributes[a];
                if (attribute.name === 'type' || attribute.name === 'src' || attribute.name === 'data-consent-category'
                    || attribute.name === 'data-consent-src' || attribute.name === 'data-consent-activated') continue;
                replacement.setAttribute(attribute.name, attribute.value);
            }
            var source = original.getAttribute('data-consent-src') || original.getAttribute('src');
            replacement.async = false;
            if (source) replacement.src = source;
            else replacement.text = original.textContent || '';
            original.setAttribute('data-consent-activated', 'true');
            if (original.parentNode) original.parentNode.insertBefore(replacement, original.nextSibling);
            else document.head.appendChild(replacement);
            created.push(replacement);
        }
        return created;
    }

    function activateEmbeds(allowed) {
        var embeds = document.querySelectorAll('[data-consent-src][data-consent-category]');
        for (var i = 0; i < embeds.length; i++) {
            var element = embeds[i];
            var category = key(element.getAttribute('data-consent-category'));
            if (!category || allowed.indexOf(category) < 0) continue;
            if (element.getAttribute('data-consent-activated')) continue;
            var source = element.getAttribute('data-consent-src');
            if (source) element.setAttribute('src', source);
            element.setAttribute('data-consent-activated', 'true');
        }
    }

    function dispatch(categories) {
        var detail = { version: String(config.version), categories: withNecessary(categories) };
        try {
            document.dispatchEvent(new CustomEvent('cms:consent', { detail: detail }));
        } catch (e) {
            // Very old browsers without CustomEvent: hosts still have window.WebWayConsent.get().
        }
    }

    function banner() { return document.querySelector('[data-cms-consent-banner]'); }

    function setBannerVisible(visible) {
        var element = banner();
        if (element) element.hidden = !visible;
    }

    function fillChoices(categories) {
        var values = withNecessary(categories || []);
        var boxes = document.querySelectorAll('[data-consent-choice]');
        for (var i = 0; i < boxes.length; i++) {
            var box = boxes[i];
            var category = key(box.getAttribute('data-consent-choice'));
            if (category === allowedAlways) {
                box.checked = true;
                box.disabled = true;
            } else {
                box.checked = values.indexOf(category) >= 0;
            }
        }
    }

    function selectedChoices() {
        var selected = [];
        var boxes = document.querySelectorAll('[data-consent-choice]');
        for (var i = 0; i < boxes.length; i++) {
            var box = boxes[i];
            var category = key(box.getAttribute('data-consent-choice'));
            if (category !== allowedAlways && box.checked) selected.push(category);
        }
        return selected;
    }

    function openBanner() {
        if (!banner()) return;
        fillChoices(readConsent() || []);
        setBannerVisible(true);
    }

    function closeBanner() { setBannerVisible(false); }

    function commit(categories) {
        var previous = readConsent();
        var previousAllowed = withNecessary(previous || []);
        var nextAllowed = withNecessary(categories);
        var revoked = false;
        for (var i = 0; i < previousAllowed.length; i++) {
            if (previousAllowed[i] !== allowedAlways && nextAllowed.indexOf(previousAllowed[i]) < 0) revoked = true;
        }
        var deleted = deleteDisallowedCookies(nextAllowed);
        saveConsent(unique(categories));
        closeBanner();
        if (revoked || (previous && deleted > 0)) {
            window.location.reload();
            return;
        }
        activateScripts(nextAllowed);
        activateEmbeds(nextAllowed);
        dispatch(nextAllowed);
    }

    function initialize() {
        var consent = readConsent();
        if (consent) {
            var allowed = withNecessary(consent);
            deleteDisallowedCookies(allowed);
            activateScripts(allowed);
            activateEmbeds(allowed);
            dispatch(allowed);
            closeBanner();
        } else {
            if (readCookie(config.cookieName) !== null) deleteDisallowedCookies([allowedAlways]);
            fillChoices([]);
            setBannerVisible(true);
        }
    }

    function bind() {
        var accept = document.querySelectorAll('[data-cms-consent-accept]');
        for (var i = 0; i < accept.length; i++) {
            accept[i].addEventListener('click', function () { commit(selectedChoices()); });
        }
        var reject = document.querySelectorAll('[data-cms-consent-reject]');
        for (var j = 0; j < reject.length; j++) {
            reject[j].addEventListener('click', function () { commit([]); });
        }
        document.addEventListener('click', function (event) {
            var trigger = event.target && event.target.closest ? event.target.closest('[data-cms-consent-open]') : null;
            if (trigger) {
                event.preventDefault();
                openBanner();
            }
        });
    }

    window.WebWayConsent = {
        get: function () { return withNecessary(readConsent() || []); },
        open: openBanner,
        close: closeBanner,
        version: function () { return String(config.version); }
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { initialize(); bind(); });
    } else {
        initialize();
        bind();
    }
})();
