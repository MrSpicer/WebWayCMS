// Concurrent editing awareness — advisory only, nothing here blocks a save (the server's version check still does).
//
// Editor screens (_LayoutAdmin renders #editingAwareness for the edit form and the zone editors): a heartbeat every
// <meta name="editing-awareness"> seconds (slower while the tab is hidden) tells the server this page is open and
// returns who else is editing the item (or its page) and what changed since the screen loaded. The banner shows
// "Jane is also editing this" and, when a change leaves the screen behind, "Bob saved this 2 minutes ago" with a
// Reload button. Closing the page sends a leave beacon.
//
// List screens: every row with [data-editing-node] (the _RowMenu partial) gets a "… editing" tag while someone has
// the item, or a page it belongs to, open.
(function () {
    'use strict';

    const meta = document.querySelector('meta[name="editing-awareness"]');
    if (!meta || !window.WebWayAdmin) return;

    const HEARTBEAT_MS = Math.max(5, parseInt(meta.content, 10) || 15) * 1000;
    const HIDDEN_HEARTBEAT_MS = Math.max(HEARTBEAT_MS * 2, 30000);
    const CLOCK_REFRESH_MS = 30000;
    const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    const EMPTY_GUID = '00000000-0000-0000-0000-000000000000';

    const T = window.WebWayText;
    const SCREEN_LABELS = {
        Form: T('the edit form'),
        PageZones: T('the page zone editor'),
        LayoutZones: T('the layout zone editor'),
        Zone: T('a zone editor')
    };

    // The change sentences, whole clauses so each language can word them: [own change, someone else's], for a
    // change to the screen's item ("this") and to something else on its page.
    const CLAUSES = {
        Created: { item: [T('You{0} saved this'), T('{0} saved this')], page: [T('You{0} added something on this page'), T('{0} added something on this page')] },
        Deleted: { item: [T('You{0} deleted this'), T('{0} deleted this')], page: [T('You{0} deleted something on this page'), T('{0} deleted something on this page')] },
        Restored: { item: [T('You{0} restored an earlier version of this'), T('{0} restored an earlier version of this')], page: [T('You{0} restored an earlier version of something on this page'), T('{0} restored an earlier version of something on this page')] },
        Published: { item: [T('You{0} published this'), T('{0} published this')], page: [T('You{0} published something on this page'), T('{0} published something on this page')] },
        Unpublished: { item: [T('You{0} took this offline'), T('{0} took this offline')], page: [T('You{0} took something on this page offline'), T('{0} took something on this page offline')] },
        VersionDeleted: { item: [T('You{0} deleted an old version of this'), T('{0} deleted an old version of this')], page: [T('You{0} deleted an old version of something on this page'), T('{0} deleted an old version of something on this page')] },
        PublishReverted: { item: [T('You{0} changed this'), T('{0} changed this')], page: [T('You{0} changed something on this page'), T('{0} changed something on this page')] },
        Submitted: { item: [T('You{0} sent this for approval'), T('{0} sent this for approval')], page: [T('You{0} sent something on this page for approval'), T('{0} sent something on this page for approval')] },
        Approved: { item: [T('You{0} approved this'), T('{0} approved this')], page: [T('You{0} approved something on this page'), T('{0} approved something on this page')] },
        Rejected: { item: [T('You{0} sent this back to draft'), T('{0} sent this back to draft')], page: [T('You{0} sent something on this page back to draft'), T('{0} sent something on this page back to draft')] },
        Saved: { item: [T('You{0} saved this'), T('{0} saved this')], page: [T('You{0} saved something on this page'), T('{0} saved something on this page')] },
        RestoredFromBin: { item: [T('You{0} restored this from the recycle bin'), T('{0} restored this from the recycle bin')], page: [T('You{0} restored something on this page from the recycle bin'), T('{0} restored something on this page from the recycle bin')] },
        Purged: { item: [T('You{0} deleted this for good'), T('{0} deleted this for good')], page: [T('You{0} deleted something on this page for good'), T('{0} deleted something on this page for good')] }
    };

    let warned = false;
    function warnOnce(error) {
        if (warned) return;
        warned = true;
        console.warn('Editing awareness: request failed; retrying on the next heartbeat.', error);
    }

    // Server times are UTC; one without a zone suffix is read as UTC too.
    function parseUtc(value) {
        if (!value) return NaN;
        return Date.parse(/[zZ]|[+-]\d\d:?\d\d$/.test(value) ? value : value + 'Z');
    }

    let clockSkewMs = 0;

    function ago(utc) {
        const seconds = Math.max(0, Math.round((Date.now() + clockSkewMs - parseUtc(utc)) / 1000));
        if (seconds < 45) return T('just now');
        const minutes = Math.round(seconds / 60);
        if (minutes < 60) return minutes === 1 ? T('1 minute ago') : T('{0} minutes ago', minutes);
        const hours = Math.round(minutes / 60);
        if (hours < 24) return hours === 1 ? T('1 hour ago') : T('{0} hours ago', hours);
        const days = Math.round(hours / 24);
        return days === 1 ? T('1 day ago') : T('{0} days ago', days);
    }

    function joinNames(names) {
        if (names.length <= 1) return names.join('');
        return T('{0} and {1}', names.slice(0, -1).join(', '), names[names.length - 1]);
    }

    // Runs fn now and then on the heartbeat (slower while hidden, again at once when the tab shows).
    function schedule(fn) {
        let timer = null;
        let running = false;
        async function tick() {
            clearTimeout(timer);
            if (!running) {
                running = true;
                try {
                    await fn();
                } finally {
                    running = false;
                }
            }
            timer = setTimeout(tick, document.hidden ? HIDDEN_HEARTBEAT_MS : HEARTBEAT_MS);
        }
        document.addEventListener('visibilitychange', function () {
            if (!document.hidden) tick();
        });
        window.addEventListener('pageshow', function (e) {
            if (e.persisted) tick();
        });
        tick();
    }

    // ── Editor screens ───────────────────────────────────────────────────────

    function startEditor(region) {
        const sessionId = WebWayAdmin.editorSessionId();
        const screen = region.dataset.screen;
        const nodeId = region.dataset.nodeId;
        const rootNodeId = GUID.test(region.dataset.rootNodeId || '') ? region.dataset.rootNodeId : null;
        const contentType = region.dataset.contentType;
        const culture = region.dataset.culture || '';
        const segment = region.dataset.segment || '';
        const initialCursor = parseInt(region.dataset.cursor, 10) || 0;
        const isZoneScreen = screen !== 'Form';

        let cursor = initialCursor;
        let editors = [];
        let lastStale = null;
        let lastInfo = null;

        // A native post of this page (e.g. the edit form) carries the cursor it loaded with, so a form that
        // re-renders after a failed save still reports the changes made since then.
        document.addEventListener('submit', function (e) {
            const form = e.target;
            if (form instanceof HTMLFormElement && WebWayAdmin.postsLocally(form)) {
                WebWayAdmin.setHiddenField(form, '__wwEditingCursor', String(initialCursor));
            }
        }, true);

        function variantLabel(v) { return v ? ' \u00b7 ' + v : ''; }

        function describeChange(change) {
            const clauses = CLAUSES[change.kind] || CLAUSES.Saved;
            const forms = (!isZoneScreen || change.isScreenItem) ? clauses.item : clauses.page;
            // The clauses are already translated (T leaves an unfilled {0} in place); fill in who.
            const clause = change.isSelf
                ? forms[0].replace('{0}', variantLabel(change.variant))
                : forms[1].replace('{0}', change.name + variantLabel(change.variant));
            const where = change.via === 'Mcp' ? T(' via MCP') : change.via === 'Api' ? T(' via the API') : (change.isSelf ? T(' in another tab') : '');
            return T('{0}{1} {2}.', clause, where, ago(change.occurredUtc));
        }

        function describeEditors() {
            const others = editors.filter(function (e) { return !e.isSelf; });
            const self = editors.filter(function (e) { return e.isSelf; });
            const lines = [];
            if (others.length > 0) {
                const sameScreen = others.filter(function (e) { return e.screen === screen; });
                const otherScreens = others.filter(function (e) { return e.screen !== screen; });
                const parts = [];
                const sameNames = unique(sameScreen.map(function (e) { return e.name + variantLabel(e.variant); }));
                if (sameNames.length > 0) {
                    parts.push(sameNames.length === 1
                        ? T('{0} is also editing this', sameNames[0])
                        : T('{0} are also editing this', joinNames(sameNames)));
                }
                otherScreens.forEach(function (e) {
                    const who = e.name + variantLabel(e.variant);
                    const what = SCREEN_LABELS[e.screen] || T('an editor');
                    parts.push(isZoneScreen ? T('{0} has {1} open on this page', who, what) : T('{0} has {1} open', who, what));
                });
                lines.push(parts.join('; ') + '.');
            }
            if (self.length > 0) {
                lines.push(T('You also have this open in another tab.'));
            }
            return lines;
        }

        function unique(values) {
            return values.filter(function (v, i) { return values.indexOf(v) === i; });
        }

        function notification(cls, icon, text, withReload) {
            const box = document.createElement('div');
            box.className = 'notification is-light admin-editing-notice ' + cls;
            const iconEl = document.createElement('span');
            iconEl.className = 'icon';
            const i = document.createElement('i');
            i.className = icon;
            i.setAttribute('aria-hidden', 'true');
            iconEl.appendChild(i);
            const textEl = document.createElement('span');
            textEl.className = 'admin-editing-text';
            textEl.textContent = text;
            box.appendChild(iconEl);
            box.appendChild(textEl);
            if (withReload) {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'button is-small is-warning admin-editing-reload';
                button.textContent = T('Reload');
                // A GET of the screen's URL, never location.reload(): after a refused save the page is a POST
                // result, and a reload would resubmit the stale form.
                button.addEventListener('click', function () { window.location.assign(window.location.href); });
                box.appendChild(button);
            }
            return box;
        }

        function render() {
            const boxes = [];
            if (lastStale) {
                boxes.push(notification('is-warning', 'fas fa-exclamation-triangle',
                    describeChange(lastStale) + ' ' + T('Reload before saving, or your save will be refused.'), true));
            }
            if (lastInfo && (!lastStale || lastInfo.id > lastStale.id)) {
                boxes.push(notification('is-info', 'fas fa-info-circle', describeChange(lastInfo), false));
            }
            describeEditors().forEach(function (line) {
                boxes.push(notification('is-info', 'fas fa-user-edit', line, false));
            });
            region.replaceChildren.apply(region, boxes);
            region.hidden = boxes.length === 0;
        }

        async function beat() {
            try {
                const status = await WebWayAdmin.fetchJson('/wadmin/editing/heartbeat', {
                    method: 'POST',
                    json: {
                        sessionId: sessionId,
                        contentType: contentType,
                        nodeId: nodeId,
                        rootNodeId: rootNodeId,
                        screen: screen,
                        culture: culture,
                        segment: segment,
                        cursor: cursor
                    }
                });
                if (!status) return;
                clockSkewMs = parseUtc(status.serverUtc) - Date.now();
                cursor = status.cursor;
                editors = status.editors || [];
                (status.changes || []).forEach(function (change) {
                    if (change.makesStale) lastStale = change;
                    else lastInfo = change;
                });
                render();
            } catch (error) {
                warnOnce(error);
            }
        }

        // Clears this page's presence at once when it closes (the server expires it anyway).
        window.addEventListener('pagehide', function () {
            if (!navigator.sendBeacon) return;
            const data = new FormData();
            data.append('__RequestVerificationToken', WebWayAdmin.token());
            data.append('sessionId', sessionId);
            navigator.sendBeacon('/wadmin/editing/leave', data);
        });

        setInterval(function () {
            if (!document.hidden && !region.hidden) render();
        }, CLOCK_REFRESH_MS);

        schedule(beat);
    }

    // ── List screens ─────────────────────────────────────────────────────────

    function startList(markers) {
        const ids = unique(markers
            .map(function (m) { return (m.dataset.editingNode || '').toLowerCase(); })
            .filter(function (id) { return GUID.test(id) && id !== EMPTY_GUID; }));
        if (ids.length === 0) return;

        function unique(values) {
            return values.filter(function (v, i) { return values.indexOf(v) === i; });
        }

        function cellFor(marker) {
            const row = marker.closest('tr');
            if (!row) return null;
            return row.querySelector('.admin-list-main') || row.querySelector('td');
        }

        function describe(entries) {
            return entries.map(function (e) {
                return (e.isSelf ? T('You (another tab)') : e.name) + ' — ' + (SCREEN_LABELS[e.screen] || T('an editor'));
            }).join('\n');
        }

        function label(entries) {
            const names = unique(entries.map(function (e) { return e.isSelf ? T('You') : e.name; }));
            return T('{0} editing', names.length === 1 ? names[0] : names.length);
        }

        function render(active) {
            markers.forEach(function (marker) {
                const id = (marker.dataset.editingNode || '').toLowerCase();
                const cell = cellFor(marker);
                if (!cell) return;
                let tag = cell.querySelector('.admin-editing-tag');
                const entries = active[id];
                if (!entries || entries.length === 0) {
                    if (tag) tag.remove();
                    return;
                }
                if (!tag) {
                    tag = document.createElement('span');
                    tag.className = 'tag is-warning is-light admin-editing-tag';
                    const icon = document.createElement('i');
                    icon.className = 'fas fa-user-edit';
                    icon.setAttribute('aria-hidden', 'true');
                    tag.appendChild(icon);
                    tag.appendChild(document.createElement('span'));
                    cell.appendChild(tag);
                }
                tag.lastChild.textContent = label(entries);
                tag.title = describe(entries);
            });
        }

        async function poll() {
            if (document.hidden) return;
            try {
                const result = await WebWayAdmin.fetchJson('/wadmin/editing/active', {
                    method: 'POST',
                    json: { nodeIds: ids }
                });
                const active = {};
                Object.keys(result || {}).forEach(function (key) { active[key.toLowerCase()] = result[key]; });
                render(active);
            } catch (error) {
                warnOnce(error);
            }
        }

        schedule(poll);
    }

    WebWayAdmin.ready(function () {
        const region = document.getElementById('editingAwareness');
        if (region && GUID.test(region.dataset.nodeId || '')) startEditor(region);

        const markers = Array.from(document.querySelectorAll('[data-editing-node]'));
        if (markers.length > 0) startList(markers);
    });
})();
