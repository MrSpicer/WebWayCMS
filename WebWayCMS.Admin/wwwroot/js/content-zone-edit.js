// Content Zone Edit - Widget CRUD (requests go through WebWayAdmin, admin.js)
// Each zone container has data-modal-id pointing to its modal

function czOwnElements(container, selector) {
    return Array.from(container.querySelectorAll(selector)).filter(function (el) {
        return el.closest('.content-zone-edit') === container;
    });
}

// The version a zone item was rendered with (its data-version), sent as expectedVersionNumber so the
// API rejects a write when the item changed since the page loaded. null means "don't check".
// Shared with content-zone-drag.js.
function czItemVersion(zoneObject) {
    const parsed = parseInt(zoneObject ? zoneObject.dataset.version : '', 10);
    return Number.isNaN(parsed) ? null : parsed;
}

function initContentZones() {
    document.querySelectorAll('.content-zone-edit').forEach(function (container) {
        if (container.dataset.czInitialized) return;
        container.dataset.czInitialized = 'true';

        const modalId = container.dataset.modalId;
        const modal = document.getElementById(modalId);
        if (!modal) return;

        const form = modal.querySelector('.cz-widget-form');
        const componentSelector = form.querySelector('.component-selector');
        const componentDescription = form.querySelector('.component-description');
        const dynamicContainer = form.querySelector('.dynamic-properties-container');
        const dynamicProperties = form.querySelector('.dynamic-properties');
        const propsJsonInput = form.querySelector('.component-props-json');
        const displayModeField = form.querySelector('.cz-display-mode-field');
        const displayModeButtons = displayModeField
            ? Array.from(displayModeField.querySelectorAll('[data-display-mode]'))
            : [];

        let editingItemId = null;
        // The edited item's version as the page rendered it, sent with the save so a concurrent
        // edit fails with the "changed by someone else" message instead of being overwritten.
        let editingItemVersion = null;
        // 'Single' or 'List'. Only list-capable widgets can be List; set from the toggle when adding
        // and from the item's metadata when editing (where the settings dialog owns the choice).
        let displayMode = 'Single';
        // The configurator only renders the current display mode's fields, so its serialized
        // values are merged over these stored/previous values: switching Single <-> List (or saving
        // in one mode) keeps the other mode's settings instead of dropping them.
        let baseProps = {};

        function parseProps(json) {
            try {
                const parsed = JSON.parse(json || '{}');
                return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
            } catch (e) {
                return {};
            }
        }

        function selectedSupportsList() {
            const option = componentSelector.options[componentSelector.selectedIndex];
            return !!option && option.dataset.supportsList === 'true';
        }

        function setDisplayMode(mode) {
            displayMode = mode === 'List' ? 'List' : 'Single';
            displayModeButtons.forEach(function (btn) {
                const active = btn.dataset.displayMode === displayMode;
                btn.classList.toggle('is-primary', active);
                btn.classList.toggle('is-selected', active);
                btn.setAttribute('aria-pressed', active ? 'true' : 'false');
            });
        }

        function updateDisplayModeField() {
            if (!displayModeField) return;
            const supportsList = selectedSupportsList();
            if (!supportsList) setDisplayMode('Single');
            // When editing, the mode is shown but changed through the settings dialog.
            displayModeField.style.display = supportsList ? '' : 'none';
            displayModeButtons.forEach(function (btn) { btn.disabled = editingItemId !== null; });
        }

        function parseDisplayMode(metadataJson) {
            try {
                const metadata = JSON.parse(metadataJson || '{}');
                const mode = metadata.DisplayMode ?? metadata.displayMode;
                return mode === 'List' || mode === 2 ? 'List' : 'Single';
            } catch (e) {
                return 'Single';
            }
        }

        displayModeButtons.forEach(function (btn) {
            btn.addEventListener('click', function () {
                if (btn.dataset.displayMode === displayMode) return;
                updatePropertiesJson();
                baseProps = parseProps(propsJsonInput ? propsJsonInput.value : '{}');
                setDisplayMode(btn.dataset.displayMode);
                // Re-render the configurator for the new mode; current values carry over.
                componentSelector.dispatchEvent(new Event('change'));
            });
        });

        // Open modal for adding new item
        czOwnElements(container, '.zone-add-btn').forEach(function (btn) {
            btn.addEventListener('click', function () {
                form.reset();
                editingItemId = null;
                editingItemVersion = null;
                baseProps = {};
                setDisplayMode('Single');
                updateDisplayModeField();
                componentSelector.disabled = false;
                modal.querySelector('.modal-card-title').textContent = WebWayText('Add Widget');
                dynamicContainer.style.display = 'none';
                dynamicProperties.innerHTML = '';
                if (propsJsonInput) propsJsonInput.value = '{}';
                modal.classList.add('is-active');
            });
        });

        // Close modal
        modal.querySelector('.modal-background').addEventListener('click', closeModal);
        modal.querySelector('.delete').addEventListener('click', closeModal);
        modal.querySelector('.cancel-btn').addEventListener('click', closeModal);

        function closeModal() {
            modal.classList.remove('is-active');
            editingItemId = null;
            editingItemVersion = null;
            componentSelector.disabled = false;
        }

        // Delete item handler
        czOwnElements(container, '.zone-delete-item').forEach(function (btn) {
            btn.addEventListener('click', async function () {
                const zoneObject = this.closest('.zone-object-edit');
                const itemId = zoneObject.dataset.itemId;
                const componentName = zoneObject.querySelector('.zone-object-label')?.textContent.trim() || WebWayText('this widget');

                if (window.WebWayAdmin.isEmptyGuid(itemId)) {
                    alert(WebWayText('Cannot delete: Item ID not found.'));
                    return;
                }

                // A container (e.g. a layout) takes the widgets in its zones with it: say how many.
                const nestedCount = zoneObject.querySelectorAll('.zone-object-edit').length;
                const message = nestedCount === 1
                    ? WebWayText('Remove "{0}" and the 1 widget inside it? They stay in their history and can be restored from there.', componentName)
                    : nestedCount > 1
                        ? WebWayText('Remove "{0}" and the {1} widgets inside it? They stay in their history and can be restored from there.', componentName, nestedCount)
                        : WebWayText('Remove "{0}"? It stays in its history and can be restored from there.', componentName);
                if (!confirm(message)) {
                    return;
                }

                try {
                    await window.WebWayAdmin.request('/api/contentzones/items/' + encodeURIComponent(itemId), {
                        method: 'DELETE',
                        fallbackError: 'Failed to delete'
                    });

                    // Reload like every other zone edit, so the page editor's toolbar (status,
                    // Publish, Discard) reflects the removal.
                    window.location.reload();
                } catch (error) {
                    console.error('Error deleting widget:', error);
                    alert(WebWayText('Failed to delete widget: {0}', error.message));
                }
            });
        });

        // Edit item handler
        czOwnElements(container, '.zone-edit-item').forEach(function (btn) {
            btn.addEventListener('click', async function () {
                const zoneObject = this.closest('.zone-object-edit');
                const itemId = zoneObject.dataset.itemId;

                if (window.WebWayAdmin.isEmptyGuid(itemId)) {
                    alert(WebWayText('Cannot edit: Item ID not found.'));
                    return;
                }

                try {
                    const data = await window.WebWayAdmin.fetchJson('/api/contentzones/items/' + encodeURIComponent(itemId), {
                        fallbackError: 'Failed to load item data'
                    });

                    editingItemId = itemId;
                    editingItemVersion = czItemVersion(zoneObject);
                    setDisplayMode(parseDisplayMode(data.metadataJson));
                    baseProps = parseProps(data.componentPropertiesJson);
                    componentSelector.value = data.componentName;
                    componentSelector.disabled = true;
                    if (propsJsonInput) propsJsonInput.value = data.componentPropertiesJson || '{}';
                    modal.querySelector('.modal-card-title').textContent = WebWayText('Edit Widget');
                    componentSelector.dispatchEvent(new Event('change'));
                    modal.classList.add('is-active');
                } catch (error) {
                    console.error('Error loading widget data:', error);
                    alert(WebWayText('Failed to load widget data: {0}', error.message));
                }
            });
        });

        // Component selection change
        componentSelector.addEventListener('change', async function (event) {
            const componentName = this.value;

            // A user picking a different widget starts from a clean configuration; programmatic
            // re-renders (edit load, Single/List toggle) keep the carried-over values.
            if (event.isTrusted) {
                baseProps = {};
                if (propsJsonInput) propsJsonInput.value = '{}';
            }
            const selectedOption = this.options[this.selectedIndex];

            componentDescription.textContent = selectedOption.dataset.description || 'Select a component to configure.';
            updateDisplayModeField();

            if (!componentName) {
                dynamicContainer.style.display = 'none';
                dynamicProperties.innerHTML = '';
                return;
            }

            try {
                // Single and List have different configuration fields. The item (editing) or the zone (adding)
                // places the form in the zone tree, so relation fields can offer "inherit from parent".
                const query = new URLSearchParams();
                if (selectedSupportsList()) query.set('displayMode', displayMode.toLowerCase());
                const zoneIdField = czOwnElements(container, '.zone-id-field')[0];
                if (editingItemId) {
                    query.set('itemId', editingItemId);
                } else if (zoneIdField && !window.WebWayAdmin.isEmptyGuid(zoneIdField.value)) {
                    query.set('zoneId', zoneIdField.value);
                }
                const queryString = query.toString();
                const formUrl = '/wadmin/widgets/registry/' + encodeURIComponent(componentName) + '/form'
                    + (queryString ? '?' + queryString : '');
                const html = await window.WebWayAdmin.fetchText(formUrl, {
                    method: 'POST',
                    json: propsJsonInput ? propsJsonInput.value : '{}',
                    fallbackError: 'Failed to load form'
                });
                dynamicProperties.innerHTML = html;
                window.WebWayAdmin.initRichTextEditors(dynamicProperties);
                dynamicContainer.style.display = 'block';

                updatePropertiesJson();

            } catch (error) {
                console.error('Error loading component form:', error);
                dynamicProperties.innerHTML = '<div class="notification is-danger">Failed to load component configuration form.</div>';
                dynamicContainer.style.display = 'block';
            }
        });

        function updatePropertiesJson() {
            if (propsJsonInput) {
                const rendered = parseProps(window.WebWayFormComponents
                    ? window.WebWayFormComponents.serializeDataProps(dynamicProperties)
                    : '{}');
                propsJsonInput.value = JSON.stringify(Object.assign({}, baseProps, rendered));
            }
        }

        dynamicProperties.addEventListener('change', updatePropertiesJson);
        dynamicProperties.addEventListener('input', updatePropertiesJson);

        // ── Widget settings (metadata) modal ─────────────────────────────────
        const settingsModalId = container.dataset.settingsModalId;
        const settingsModal = document.getElementById(settingsModalId);
        if (settingsModal) {
            const settingsFields = settingsModal.querySelector('.cz-settings-fields');
            const settingsError = settingsModal.querySelector('.cz-modal-error');
            const settingsTitle = settingsModal.querySelector('.modal-card-title');
            let settingsItemId = null;
            let settingsComponentName = null;
            let settingsItemVersion = null;

            // The Permissions panel, rendered only for who may manage roles: a grid loaded when the tab is first
            // opened, saved on its own. A zone's cog opens the dialog with only this panel.
            const settingsForm = settingsModal.querySelector('.cz-settings-form');
            const settingsSave = settingsModal.querySelector('.cz-settings-save');
            const settingsTabs = settingsModal.querySelector('.cz-settings-tabs');
            const permissionsPanel = settingsModal.querySelector('.cz-permissions-panel');
            const permissionsSave = settingsModal.querySelector('.cz-permissions-save');
            let permissionsUrl = null;
            let permissionsLoaded = false;
            // Counts the dialog's openings: an answer that arrives after it was closed or opened for another item is dropped.
            let permissionsOpening = 0;

            function changedPermissionCells() {
                return Array.from(permissionsPanel.querySelectorAll('.cz-permission-cell')).filter(function (select) {
                    return select.value !== select.dataset.was;
                });
            }

            async function loadPermissions() {
                const opening = permissionsOpening;
                permissionsLoaded = true;
                permissionsPanel.textContent = WebWayText('Loading permissions…');
                try {
                    const html = await window.WebWayAdmin.fetchText(permissionsUrl, { fallbackError: 'Failed to load the permissions' });
                    if (opening === permissionsOpening) permissionsPanel.innerHTML = html;
                } catch (error) {
                    if (opening !== permissionsOpening) return;
                    console.error('Error loading permissions:', error);
                    permissionsPanel.textContent = '';
                    permissionsLoaded = false;
                    showSettingsError(error.message);
                }
            }

            function showSettingsTab(name) {
                if (!permissionsPanel) return;
                const permissions = name === 'permissions';
                settingsTabs.querySelectorAll('[data-settings-tab]').forEach(function (tab) {
                    const active = tab.dataset.settingsTab === name;
                    tab.classList.toggle('is-active', active);
                    tab.querySelector('a').setAttribute('aria-selected', active ? 'true' : 'false');
                });
                settingsForm.hidden = permissions;
                settingsSave.hidden = permissions;
                permissionsPanel.hidden = !permissions;
                permissionsSave.hidden = !permissions;
                settingsModal.classList.toggle('is-permissions', permissions);
                hideSettingsError();
                if (permissions && !permissionsLoaded) loadPermissions();
            }

            // Starts the dialog for another item (or none): nothing of the last one stays.
            function resetPermissions(url) {
                if (!permissionsPanel) return;
                permissionsOpening++;
                permissionsUrl = url;
                permissionsLoaded = false;
                permissionsPanel.textContent = '';
                permissionsSave.disabled = true;
                settingsTabs.hidden = false;
                showSettingsTab('settings');
            }

            if (permissionsPanel) {
                settingsTabs.querySelectorAll('[data-settings-tab]').forEach(function (tab) {
                    tab.addEventListener('click', function (e) {
                        e.preventDefault();
                        showSettingsTab(tab.dataset.settingsTab);
                    });
                });

                permissionsPanel.addEventListener('change', function () {
                    permissionsSave.disabled = changedPermissionCells().length === 0;
                });

                permissionsSave.addEventListener('click', async function () {
                    const opening = permissionsOpening;
                    const cells = changedPermissionCells().map(function (select) {
                        return {
                            role: select.closest('[data-role]').dataset.role,
                            permission: select.closest('[data-permission]').dataset.permission,
                            effect: select.value
                        };
                    });
                    if (cells.length === 0) return;

                    permissionsSave.disabled = true;
                    hideSettingsError();
                    try {
                        const html = await window.WebWayAdmin.fetchText(permissionsUrl, {
                            method: 'POST',
                            json: { cells: cells },
                            fallbackError: 'Failed to save the permissions'
                        });
                        if (opening !== permissionsOpening) return;
                        permissionsPanel.innerHTML = html;
                        permissionsPanel.querySelector('.cz-permission-result')?.focus();
                    } catch (error) {
                        if (opening !== permissionsOpening) return;
                        console.error('Error saving permissions:', error);
                        permissionsSave.disabled = false;
                        showSettingsError(error.message);
                    }
                });

                const zoneButton = document.querySelector('.zone-permissions[data-zone-container="' + container.id + '"]');
                if (zoneButton) {
                    zoneButton.addEventListener('click', function () {
                        resetPermissions(zoneButton.dataset.permissionsUrl);
                        settingsTitle.textContent = WebWayText('Zone Permissions — {0}', zoneButton.dataset.zoneName);
                        settingsFields.innerHTML = '';
                        settingsTabs.hidden = true;
                        settingsModal.classList.add('is-active');
                        showSettingsTab('permissions');
                    });
                }
            }

            function showSettingsError(message) {
                settingsError.textContent = message;
                settingsError.style.display = '';
            }

            function hideSettingsError() {
                settingsError.textContent = '';
                settingsError.style.display = 'none';
            }

            function closeSettings() {
                settingsModal.classList.remove('is-active');
                settingsItemId = null;
                settingsComponentName = null;
                settingsItemVersion = null;
                resetPermissions(null);
            }

            settingsModal.querySelector('.modal-background').addEventListener('click', closeSettings);
            settingsModal.querySelector('.modal-card-head .delete').addEventListener('click', closeSettings);
            settingsModal.querySelectorAll('.cancel-btn').forEach(function (btn) {
                btn.addEventListener('click', closeSettings);
            });

            // Open the settings (metadata) editor for an item
            czOwnElements(container, '.zone-settings-item').forEach(function (btn) {
                btn.addEventListener('click', async function () {
                    const zoneObject = this.closest('.zone-object-edit');
                    settingsItemId = zoneObject.dataset.itemId;
                    settingsComponentName = zoneObject.dataset.componentName || WebWayText('widget');
                    settingsItemVersion = czItemVersion(zoneObject);

                    if (window.WebWayAdmin.isEmptyGuid(settingsItemId)) {
                        alert(WebWayText('Cannot open settings: item ID not found.'));
                        return;
                    }

                    settingsTitle.textContent = WebWayText('Widget Settings — {0}', settingsComponentName);
                    settingsFields.innerHTML = '<p class="has-text-grey">Loading settings…</p>';
                    hideSettingsError();
                    resetPermissions(zoneObject.dataset.permissionsUrl);
                    settingsModal.classList.add('is-active');

                    try {
                        const data = await window.WebWayAdmin.fetchJson('/api/contentzones/items/' + encodeURIComponent(settingsItemId), {
                            fallbackError: 'Failed to load item'
                        });

                        settingsFields.innerHTML = await window.WebWayAdmin.fetchText(
                            '/wadmin/widgets/registry/' + encodeURIComponent(settingsComponentName) + '/metadata-form', {
                                method: 'POST',
                                json: data.metadataJson || '{}',
                                fallbackError: 'Failed to load the settings form'
                            });
                    } catch (error) {
                        console.error('Error loading widget settings:', error);
                        settingsFields.innerHTML = '';
                        showSettingsError(error.message);
                    }
                });
            });

            // Save the item's metadata
            settingsModal.querySelector('.cz-settings-save').addEventListener('click', async function () {
                if (!settingsItemId) return;

                try {
                    const metadataJson = window.WebWayFormComponents
                        ? window.WebWayFormComponents.serializeDataProps(settingsModal)
                        : '{}';

                    await window.WebWayAdmin.request('/api/contentzones/items/' + encodeURIComponent(settingsItemId) + '/metadata', {
                        method: 'PUT',
                        json: { metadataJson: metadataJson, expectedVersionNumber: settingsItemVersion },
                        fallbackError: 'Failed to save settings'
                    });

                    window.location.reload();
                } catch (error) {
                    console.error('Error saving widget settings:', error);
                    showSettingsError(error.message);
                }
            });
        }

        // Save widget
        modal.querySelector('.save-widget-btn').addEventListener('click', async function () {
            updatePropertiesJson();

            const componentName = componentSelector.value;
            if (!componentName) {
                alert(WebWayText('Please select a component.'));
                return;
            }

            const zoneIdField = czOwnElements(container, '.zone-id-field')[0];
            const zoneId = zoneIdField ? zoneIdField.value : null;
            const propertiesJson = propsJsonInput.value;
            const parentPageNodeIdField = form.querySelector('[name="parentPageNodeId"]');
            const slotNameField = form.querySelector('[name="slotName"]');

            try {
                await window.WebWayAdmin.request('/api/contentzones/items', {
                    method: 'POST',
                    fallbackError: 'Failed to save',
                    json: {
                        zoneId: window.WebWayAdmin.isEmptyGuid(zoneId) ? null : zoneId,
                        parentPageNodeId: parentPageNodeIdField ? parentPageNodeIdField.value : null,
                        slotName: slotNameField ? slotNameField.value : null,
                        itemId: editingItemId,
                        componentName: componentName,
                        componentPropertiesJson: propertiesJson,
                        // Updates carry the version the page rendered so a concurrent edit is
                        // rejected instead of overwritten.
                        expectedVersionNumber: editingItemId ? editingItemVersion : null,
                        // New items carry the Single/List choice; updates keep the stored metadata.
                        metadataJson: !editingItemId && selectedSupportsList()
                            ? JSON.stringify({ DisplayMode: displayMode })
                            : null
                    }
                });

                window.location.reload();
            } catch (error) {
                console.error('Error saving widget:', error);
                alert(WebWayText('Failed to save widget: {0}', error.message));
            }
        });
    });
}

window.WebWayAdmin.ready(initContentZones);
