// Admin JS — shared helpers (window.WebWayAdmin), burger toggle, delete modal, confirm forms

// Shared helpers for every admin script. admin.js is loaded by _LayoutAdmin before any other admin
// script, so the others can rely on window.WebWayAdmin being defined.
window.WebWayAdmin = (function () {
    const EMPTY_GUID = '00000000-0000-0000-0000-000000000000';

    // The antiforgery request token: the layout's csrf-token meta tag, else a rendered hidden input.
    function token() {
        const meta = document.querySelector('meta[name="csrf-token"]');
        if (meta && meta.content) return meta.content;
        const input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // This page load's editor session id: random per load (not kept in sessionStorage, which a duplicated
    // tab copies). Every request() sends it as a header and every native POST form as a field, so a change
    // this page makes is recorded with it and its own editing-awareness banner leaves it out.
    const SESSION_HEADER = 'X-WebWay-Editor-Session';
    const SESSION_FIELD = '__wwEditorSession';
    const sessionId = (window.crypto && typeof window.crypto.randomUUID === 'function')
        ? window.crypto.randomUUID()
        : 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
            const r = window.crypto.getRandomValues(new Uint8Array(1))[0] % 16;
            return (c === 'x' ? r : (r & 0x3) | 0x8).toString(16);
        });

    function editorSessionId() {
        return sessionId;
    }

    // A same-site request keeps the screen's variant (the layout's content-variant-* meta tags), so the zone
    // editor's widget API reads and writes the language being edited. An explicit culture/segment wins.
    function withVariant(url) {
        const culture = document.querySelector('meta[name="content-variant-culture"]')?.content || '';
        const segment = document.querySelector('meta[name="content-variant-segment"]')?.content || '';
        if ((!culture && !segment) || typeof url !== 'string' || !url.startsWith('/')) return url;
        const parsed = new URL(url, window.location.origin);
        if (culture && !parsed.searchParams.has('culture')) parsed.searchParams.set('culture', culture);
        if (segment && !parsed.searchParams.has('segment')) parsed.searchParams.set('segment', segment);
        return parsed.pathname + parsed.search;
    }

    // fetch() with the antiforgery header. options: method, json (serialized as the JSON body),
    // body (sent as is, e.g. FormData), fallbackError. A non-2xx response throws an Error carrying the
    // server's { error } message, or fallbackError when the body has none (or is not JSON).
    async function request(url, options) {
        const opts = options || {};
        const headers = { 'RequestVerificationToken': token() };
        headers[SESSION_HEADER] = sessionId;
        let body = opts.body;
        if (opts.json !== undefined) {
            headers['Content-Type'] = 'application/json';
            body = JSON.stringify(opts.json);
        }
        const response = await fetch(withVariant(url), { method: opts.method || 'GET', headers: headers, body: body });
        if (!response.ok) {
            const data = await response.json().catch(function () { return {}; });
            throw new Error((data && data.error) || (opts.fallbackError ? WebWayText(opts.fallbackError) : WebWayText('Request failed')));
        }
        return response;
    }

    async function fetchJson(url, options) {
        const response = await request(url, options);
        const text = await response.text();
        return text ? JSON.parse(text) : null;
    }

    async function fetchText(url, options) {
        const response = await request(url, options);
        return response.text();
    }

    function ready(fn) {
        if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', fn);
        } else {
            fn();
        }
    }

    function isEmptyGuid(id) {
        return !id || id === EMPTY_GUID;
    }

    // Adds (or refreshes) a hidden field on a form about to be posted.
    function setHiddenField(form, name, value) {
        let input = form.querySelector('input[type="hidden"][name="' + name + '"]');
        if (!input) {
            input = document.createElement('input');
            input.type = 'hidden';
            input.name = name;
            form.appendChild(input);
        }
        input.value = value;
    }

    // Whether a form posts to this site (only those carry the session id).
    function postsLocally(form) {
        if ((form.getAttribute('method') || 'get').toLowerCase() !== 'post') return false;
        try {
            return new URL(form.action || window.location.href, window.location.href).origin === window.location.origin;
        } catch (e) {
            return false;
        }
    }

    return {
        token: token, request: request, fetchJson: fetchJson, fetchText: fetchText, ready: ready, isEmptyGuid: isEmptyGuid,
        editorSessionId: editorSessionId, setHiddenField: setHiddenField, postsLocally: postsLocally,
        // Script texts in the admin's language (cms-text.js, loaded first).
        text: window.WebWayText
    };
})();

// Every native POST to the site carries this page's editor session id (see editorSessionId()). Capture phase,
// so it is in place before any submit handler copies the form.
document.addEventListener('submit', function (e) {
    const form = e.target;
    if (form instanceof HTMLFormElement && WebWayAdmin.postsLocally(form)) {
        WebWayAdmin.setHiddenField(form, '__wwEditorSession', WebWayAdmin.editorSessionId());
    }
}, true);

// A form with data-confirm="message" asks before it submits (page history, page zone editor, ...).
document.addEventListener('submit', function (e) {
    const form = e.target;
    if (form instanceof HTMLFormElement && form.dataset.confirm && !window.confirm(form.dataset.confirm)) {
        e.preventDefault();
    }
});

document.addEventListener('DOMContentLoaded', function () {

    // ── Navbar burger ──────────────────────────────────────────
    const burger = document.getElementById('adminBurger');
    const navMenu = document.getElementById('adminNav');

    if (burger && navMenu) {
        burger.addEventListener('click', function () {
            const isActive = navMenu.classList.toggle('is-active');
            burger.classList.toggle('is-active', isActive);
            burger.setAttribute('aria-expanded', isActive.toString());
        });
    }

    // ── Navbar dropdowns (Content, Advanced, language) ─────────────────
    // One open at a time; closes on outside click / Escape.
    const navbarDropdowns = Array.from(document.querySelectorAll('.admin-navbar [data-navbar-dropdown]'))
        .map(function (dropdown) { return { dropdown: dropdown, trigger: dropdown.querySelector('.navbar-link') }; })
        .filter(function (d) { return d.trigger; });

    function setNavbarDropdown(d, open) {
        d.dropdown.classList.toggle('is-active', open);
        d.trigger.setAttribute('aria-expanded', open.toString());
    }

    navbarDropdowns.forEach(function (d) {
        d.trigger.addEventListener('click', function (e) {
            e.preventDefault();
            const open = !d.dropdown.classList.contains('is-active');
            navbarDropdowns.forEach(function (other) {
                if (other !== d) setNavbarDropdown(other, false);
            });
            setNavbarDropdown(d, open);
        });
    });

    if (navbarDropdowns.length > 0) {
        document.addEventListener('click', function (e) {
            navbarDropdowns.forEach(function (d) {
                if (!d.dropdown.contains(e.target)) setNavbarDropdown(d, false);
            });
        });

        document.addEventListener('keydown', function (e) {
            if (e.key !== 'Escape') return;
            navbarDropdowns.forEach(function (d) {
                if (d.dropdown.classList.contains('is-active')) {
                    setNavbarDropdown(d, false);
                    d.trigger.focus();
                }
            });
        });
    }

    // ── List row "⋯" menus ────────────────────────────────────
    // One open at a time; closes on outside click / Escape; arrow keys move between items.
    (function () {
        let openMenu = null;

        function menuItems(dropdown) {
            return Array.from(dropdown.querySelectorAll('.dropdown-item'));
        }

        function closeMenu(returnFocus) {
            if (!openMenu) return;
            const trigger = openMenu.querySelector('[data-row-menu-trigger]');
            openMenu.classList.remove('is-active');
            trigger.setAttribute('aria-expanded', 'false');
            if (returnFocus) trigger.focus();
            openMenu = null;
        }

        function openRowMenu(dropdown, focusFirst) {
            closeMenu(false);
            dropdown.classList.add('is-active');
            dropdown.querySelector('[data-row-menu-trigger]').setAttribute('aria-expanded', 'true');
            openMenu = dropdown;
            // Flip upward when the menu would run past the bottom of the viewport and fits above.
            dropdown.classList.remove('is-up');
            const rect = dropdown.querySelector('.dropdown-menu').getBoundingClientRect();
            const triggerTop = dropdown.getBoundingClientRect().top;
            if (rect.bottom > window.innerHeight && triggerTop > rect.height) {
                dropdown.classList.add('is-up');
            }
            if (focusFirst) {
                const items = menuItems(dropdown);
                if (items[0]) items[0].focus();
            }
        }

        document.addEventListener('click', function (e) {
            const trigger = e.target.closest('[data-row-menu-trigger]');
            if (trigger) {
                e.preventDefault();
                const dropdown = trigger.closest('.dropdown');
                if (dropdown === openMenu) {
                    closeMenu(false);
                } else {
                    openRowMenu(dropdown, false);
                }
                return;
            }
            if (openMenu && !openMenu.contains(e.target)) {
                closeMenu(false);
            } else if (openMenu && e.target.closest('.dropdown-item')) {
                // Refocus the trigger first so the delete modal (registered below) restores focus to it.
                closeMenu(true);
            }
        });

        document.addEventListener('keydown', function (e) {
            const trigger = e.target.closest && e.target.closest('[data-row-menu-trigger]');
            if (trigger && e.key === 'ArrowDown') {
                e.preventDefault();
                openRowMenu(trigger.closest('.dropdown'), true);
                return;
            }
            if (!openMenu) return;
            if (e.key === 'Escape') {
                closeMenu(true);
                return;
            }
            if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
            const items = menuItems(openMenu);
            const index = items.indexOf(document.activeElement);
            if (index === -1) return;
            e.preventDefault();
            const next = e.key === 'ArrowDown'
                ? items[(index + 1) % items.length]
                : items[(index - 1 + items.length) % items.length];
            next.focus();
        });
    })();

    // ── Delete Confirmation Modal ──────────────────────────────
    (function () {
        const modal = document.getElementById('deleteConfirmModal');
        if (!modal) return;

        const form = document.getElementById('deleteConfirmForm');
        const msgEl = document.getElementById('deleteModalMessage');
        const titleEl = document.getElementById('deleteModalTitle');
        const confirmLabel = document.getElementById('deleteModalConfirmLabel');
        const passwordField = document.getElementById('deleteModalPasswordField');
        const passwordInput = document.getElementById('deleteModalPassword');
        let triggerEl = null;

        function getFocusable() {
            return Array.from(modal.querySelectorAll(
                'button:not([disabled]), [href], input, select, textarea, [tabindex]:not([tabindex="-1"])'
            ));
        }

        // A trigger may carry data-delete-descendants (a count, all depths) and data-delete-descendant-label /
        // -label-plural (the nouns, already translated, e.g. "child page" / "child pages"): the confirm then says
        // what goes with the item.
        // data-delete-bin: the delete moves the item to the recycle bin, so the dialog says so.
        function deleteMessage(name, count, label, pluralLabel, toBin) {
            const n = parseInt(count, 10);
            if (!(n > 0)) {
                return toBin
                    ? WebWayText('Move "{0}" to the recycle bin? It can be restored from there.', name)
                    : WebWayText('Delete "{0}"? This cannot be undone.', name);
            }
            const noun = n === 1 ? (label || WebWayText('child item')) : (pluralLabel || WebWayText('child items'));
            return toBin
                ? WebWayText('Move "{0}" and its {1} {2} to the recycle bin? They can be restored from there.', name, n, noun)
                : WebWayText('Delete "{0}" and its {1} {2}? This cannot be undone.', name, n, noun);
        }

        // data-delete-message replaces the generated message; data-delete-password asks for the
        // acting user's password (posted as CurrentPassword) before a destructive action.
        function openModal(name, actionUrl, count, label, pluralLabel, message, askPassword, toBin) {
            triggerEl = document.activeElement;
            form.action = actionUrl;
            msgEl.textContent = message || deleteMessage(name, count, label, pluralLabel, toBin);
            titleEl.textContent = toBin ? WebWayText('Move to recycle bin') : WebWayText('Confirm Delete');
            if (confirmLabel) confirmLabel.textContent = toBin ? WebWayText('Move to recycle bin') : WebWayText('Delete');
            if (passwordField) {
                passwordField.hidden = !askPassword;
                passwordInput.required = askPassword;
                passwordInput.value = '';
            }
            modal.style.display = '';
            modal.classList.add('is-active');
            if (askPassword && passwordInput) { passwordInput.focus(); return; }
            const focusable = getFocusable();
            if (focusable[0]) focusable[0].focus();
        }

        function closeModal() {
            modal.classList.remove('is-active');
            modal.style.display = 'none';
            if (triggerEl) triggerEl.focus();
        }

        // Focus trap
        modal.addEventListener('keydown', function (e) {
            if (!modal.classList.contains('is-active')) return;
            if (e.key === 'Escape') { closeModal(); return; }
            if (e.key !== 'Tab') return;
            const focusable = getFocusable();
            const first = focusable[0];
            const last = focusable[focusable.length - 1];
            if (e.shiftKey && document.activeElement === first) {
                e.preventDefault();
                last.focus();
            } else if (!e.shiftKey && document.activeElement === last) {
                e.preventDefault();
                first.focus();
            }
        });

        document.getElementById('deleteModalClose').addEventListener('click', closeModal);
        document.getElementById('deleteModalCancel').addEventListener('click', closeModal);
        document.getElementById('deleteModalBg').addEventListener('click', closeModal);

        // Wire delete trigger buttons
        document.addEventListener('click', function (e) {
            const btn = e.target.closest('[data-delete-trigger]');
            if (!btn) return;
            e.preventDefault();
            openModal(btn.dataset.deleteName || WebWayText('this item'), btn.dataset.deleteUrl,
                btn.dataset.deleteDescendants, btn.dataset.deleteDescendantLabel, btn.dataset.deleteDescendantLabelPlural,
                btn.dataset.deleteMessage, btn.dataset.deletePassword === 'true', btn.dataset.deleteBin === 'true');
        });
    })();

});

// ── CKEditor (rich text editor) ────────────────────────────
// _LayoutAdmin loads the CKEditor CDN bundle on every admin page. Every textarea.rich-text-editor
// becomes an editor: the page's on load, and a form inserted later (page config fields, the zone
// editor's widget form) when its script calls WebWayAdmin.initRichTextEditors(container).
// Each editor writes its HTML back to its textarea on every change and fires a bubbling `input`
// event, so code that reads the textarea (a form post, serializeDataProps) always sees the
// current content.
const richTextEditors = new Map(); // textarea → Promise<editor>
let richTextLicenseWarned = false;

function richTextLicenseKey() {
	// License key injected server-side via the ckeditor-license-key meta tag (see _LayoutAdmin).
	// window.__APP_CONFIG__ is still honored if a host chooses to set it.
	return (window.__APP_CONFIG__ && window.__APP_CONFIG__.ckEditorLicenseKey)
		|| (document.querySelector('meta[name="ckeditor-license-key"]')?.content)
		|| '';
}

function initRichTextEditors(root) {
	if (typeof CKEDITOR === 'undefined') {
		return; // CKEditor CDN failed to load.
	}

	// Editors whose textarea was replaced (a re-rendered config form) are destroyed.
	richTextEditors.forEach((pending, element) => {
		if (!element.isConnected) {
			richTextEditors.delete(element);
			pending.then(editor => editor.destroy()).catch(() => { });
		}
	});

	const elements = Array.from((root || document).querySelectorAll('textarea.rich-text-editor'))
		.filter(element => !richTextEditors.has(element));
	if (elements.length === 0) {
		return;
	}

	// The CDN build has no evaluation mode: without a key create() throws license-key-missing.
	const licenseKey = richTextLicenseKey();
	if (!licenseKey) {
		if (!richTextLicenseWarned) {
			richTextLicenseWarned = true;
			console.warn('CKEditor license key not configured (CKEditor:LicenseKey); rich-text fields stay plain textareas.');
		}
		return;
	}

	elements.forEach(element => {
		const pending = createRichTextEditor(element, licenseKey);
		richTextEditors.set(element, pending);
		pending.catch(error => {
			richTextEditors.delete(element);
			console.error('CKEditor failed to start:', error);
		});
	});
}

function createRichTextEditor(editorElement, licenseKey) {
	const {
		ClassicEditor,
		Essentials,
		Bold,
		Italic,
		Underline,
		Strikethrough,
		Code,
		BlockQuote,
		Heading,
		Link,
		List,
		Indent,
		IndentBlock,
		Paragraph,
		Font,
		FontSize,
		FontFamily,
		FontColor,
		FontBackgroundColor,
		Alignment,
		Table,
		TableToolbar,
		CodeBlock,
		HorizontalLine,
		SpecialCharacters,
		RemoveFormat,
		Highlight,
		SourceEditing,
		HtmlEmbed,
		GeneralHtmlSupport
	} = CKEDITOR;

	// The interface in the admin's language (the layout loads that translation file); the content language is
	// the culture being edited.
	const uiLanguage = document.querySelector('meta[name="ckeditor-language"]')?.content || '';
	const contentLanguage = document.querySelector('meta[name="content-variant-culture"]')?.content || '';
	const language = {};
	if (uiLanguage) language.ui = uiLanguage;
	if (contentLanguage) language.content = contentLanguage;

	return ClassicEditor
		.create(editorElement, {
			licenseKey: licenseKey,
			language: language,
			translations: uiLanguage && window.CKEDITOR_TRANSLATIONS ? [window.CKEDITOR_TRANSLATIONS] : undefined,
			plugins: [
				Essentials, Bold, Italic, Underline, Strikethrough, Code, BlockQuote,
				Heading, Link, List, Indent, IndentBlock, Paragraph,
				Font, FontSize, FontFamily, FontColor, FontBackgroundColor, Alignment,
				Table, TableToolbar, CodeBlock, HorizontalLine, SpecialCharacters,
				RemoveFormat, Highlight, SourceEditing, HtmlEmbed, GeneralHtmlSupport
			],
			toolbar: [
				'htmlEmbed',
				'undo', 'redo', '|',
				'heading', '|',
				'bold', 'italic', 'underline', 'strikethrough', 'removeFormat', '|',
				'fontSize', 'fontFamily', 'fontColor', 'fontBackgroundColor', 'highlight', '|',
				'link', 'bulletedList', 'numberedList', 'indent', '|',
				'blockQuote', 'code', 'codeBlock', '|',
				'insertTable', 'horizontalLine', '|',
				'specialCharacters', '|',
				'alignment', '|',
				'undo', 'redo', '|',
				'sourceEditing'
			],
			table: {
				contentToolbar: ['tableColumn', 'tableRow', 'mergeTableCells']
			},
			htmlSupport: {
				allow: [
					{
						name: /.*/,
						attributes: true,
						classes: true,
						styles: true
					}
				]
			}
		})
		.then(editor => {
			editor.model.document.on('change:data', () => {
				editor.updateSourceElement();
				editorElement.dispatchEvent(new Event('input', { bubbles: true }));
			});
			return editor;
		});
}

window.WebWayAdmin.initRichTextEditors = initRichTextEditors;
window.WebWayAdmin.ready(() => initRichTextEditors(document));

// ── UTC date fields ────────────────────────────────────────────
// The schedule dates are stored in UTC but entered and shown in the browser's local time (FormDateTime "utc"
// variant): the visible datetime-local input has no name; its data-utc-input names the hidden input that posts the
// UTC value (yyyy-MM-ddTHH:mm). [data-utc-time] elements (read views, status badges) and "yyyy-MM-dd HH:mm UTC"
// times in a flash message are rewritten in local time.
const pad2 = n => String(n).padStart(2, '0');
const parseUtc = value => {
	const m = /^(\d{4})-(\d{2})-(\d{2})[T ](\d{2}):(\d{2})/.exec(value || '');
	return m ? new Date(Date.UTC(+m[1], +m[2] - 1, +m[3], +m[4], +m[5])) : null;
};
const localInputValue = d => `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}T${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
const utcValue = d => `${d.getUTCFullYear()}-${pad2(d.getUTCMonth() + 1)}-${pad2(d.getUTCDate())}T${pad2(d.getUTCHours())}:${pad2(d.getUTCMinutes())}`;
const localText = d => d.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });

function syncUtcInput(input) {
	const hidden = document.getElementById(input.dataset.utcInput);
	if (!hidden) return;
	const local = input.value ? new Date(input.value) : null; // a datetime-local value parses as local time
	hidden.value = local && !isNaN(local.getTime()) ? utcValue(local) : '';
}

function initUtcFields(root) {
	root.querySelectorAll('input[data-utc-input]').forEach(input => {
		const hidden = document.getElementById(input.dataset.utcInput);
		const utc = parseUtc(hidden?.value);
		input.value = utc ? localInputValue(utc) : '';
		const hint = input.closest('.control')?.querySelector('[data-utc-zone-hint]');
		if (hint) hint.textContent = WebWayText('Time zone: {0}', Intl.DateTimeFormat().resolvedOptions().timeZone || WebWayText('local'));
	});
	root.querySelectorAll('[data-utc-time]').forEach(el => {
		const utc = parseUtc(el.dataset.utcTime);
		if (utc) el.textContent = localText(utc);
	});
	root.querySelectorAll('.admin-flash .notification').forEach(el => {
		el.textContent = el.textContent.replace(/(\d{4}-\d{2}-\d{2} \d{2}:\d{2}) UTC/g, (all, t) => {
			const utc = parseUtc(t);
			return utc ? localText(utc) : all;
		});
	});
}

['input', 'change'].forEach(type => document.addEventListener(type, e => {
	if (e.target instanceof HTMLInputElement && e.target.dataset.utcInput) syncUtcInput(e.target);
}));
window.WebWayAdmin.initUtcFields = initUtcFields;
window.WebWayAdmin.ready(() => initUtcFields(document));
