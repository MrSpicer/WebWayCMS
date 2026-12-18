// Shared form component behaviours loaded by both static admin forms
// and dynamically-rendered config sub-forms.
(function () {
    document.addEventListener('DOMContentLoaded', function () {
        initAllEntityPickers();
    });

    // A relation field of a widget configuration in a nested zone can "inherit from parent" instead of
    // naming an item (the Entity Picker's Select item / Inherit from parent toggle). Delegated, because the
    // configuration forms are injected after load.
    document.addEventListener('click', function (event) {
        var toggle = event.target.closest ? event.target.closest('.entity-picker-inherit-toggle') : null;
        if (!toggle) return;
        var container = toggle.closest('.entity-picker-inherit');
        if (!container) return;
        setInheritMode(container, toggle.dataset.inheritModeValue === 'inherit' ? 'inherit' : 'select');
        // Lets a listening form (the zone editor) re-serialize its values.
        container.dispatchEvent(new Event('change', { bubbles: true }));
    });

    // Choosing another source shows that source's Item choice (single fields only).
    document.addEventListener('change', function (event) {
        if (!event.target.matches || !event.target.matches('.entity-picker-inherit-select')) return;
        showInheritItems(event.target.closest('.entity-picker-inherit'));
    });

    function showInheritItems(container) {
        if (!container) return;
        var select = container.querySelector('.entity-picker-inherit-select');
        var value = select ? select.value : '';
        container.querySelectorAll('.entity-picker-inherit-item-field').forEach(function (field) {
            field.classList.toggle('is-hidden', field.dataset.inheritBinding !== value);
        });
    }

    function setInheritMode(container, mode) {
        container.dataset.inheritMode = mode;
        container.querySelectorAll('.entity-picker-inherit-toggle').forEach(function (btn) {
            var active = btn.dataset.inheritModeValue === mode;
            btn.classList.toggle('is-primary', active);
            btn.classList.toggle('is-selected', active);
            btn.setAttribute('aria-pressed', active ? 'true' : 'false');
        });
        var source = container.querySelector('.entity-picker-inherit-source');
        if (source) source.classList.toggle('is-hidden', mode !== 'inherit');
        var field = container.parentElement;
        var picker = field ? (field.querySelector('.entity-picker-multi') || field.querySelector('.entity-picker-actions')) : null;
        if (picker) picker.classList.toggle('is-hidden', mode === 'inherit');
    }

    function readInheritBinding(container) {
        var select = container.querySelector('.entity-picker-inherit-select');
        var parsed;
        try {
            parsed = JSON.parse(select && select.value ? select.value : 'null');
        } catch (e) {
            return null;
        }
        if (!parsed || typeof parsed !== 'object' || !parsed.type) return null;
        var binding = { type: parsed.type, relation: parsed.relation || null };
        // The picked related item (single fields), when not the default first one.
        var itemField = Array.prototype.find.call(container.querySelectorAll('.entity-picker-inherit-item-field'), function (field) {
            return field.dataset.inheritBinding === select.value;
        });
        var item = itemField ? itemField.querySelector('.entity-picker-inherit-item') : null;
        if (item && item.value) binding.item = item.value;
        return binding;
    }

    function initAllEntityPickers() {
        document.querySelectorAll('select.entity-picker').forEach(function (select) {
            if (select.dataset.entityPickerInitialized) return;
            select.dataset.entityPickerInitialized = 'true';

            var entityType = select.dataset.entityType;
            if (!entityType) return;

            loadEntityPickerOptions(select, entityType);
        });

        document.querySelectorAll('.entity-picker-multi').forEach(initMultiEntityPicker);

        var observer = new MutationObserver(function (mutations) {
            mutations.forEach(function (mutation) {
                mutation.addedNodes.forEach(function (node) {
                    if (node.nodeType === 1) {
                        if (node.matches && node.matches('select.entity-picker')) {
                            loadEntityPickerOptions(node, node.dataset.entityType);
                        }
                        if (node.matches && node.matches('.entity-picker-multi')) {
                            initMultiEntityPicker(node);
                        }
                        if (node.querySelectorAll) {
                            node.querySelectorAll('select.entity-picker').forEach(function (s) {
                                loadEntityPickerOptions(s, s.dataset.entityType);
                            });
                            node.querySelectorAll('.entity-picker-multi').forEach(initMultiEntityPicker);
                        }
                    }
                });
            });
        });

        observer.observe(document.body, { childList: true, subtree: true });
    }

    // The picker's list endpoint answers [{ id, title }] (see entityId / entityTitle).
    function fetchEntities(endpoint) {
        return window.WebWayAdmin.fetchJson(endpoint, { fallbackError: 'Failed to load entities' });
    }

    // The target type's names (data-type-name / data-type-plural, from its content type registration),
    // falling back to the raw entity type.
    function typeNames(el, entityType) {
        var name = (el && el.dataset.typeName) || '';
        var plural = (el && el.dataset.typePlural) || '';
        return {
            name: name,
            plural: plural || (name ? name + 's' : entityType + 's')
        };
    }

    // The single-option placeholder a picker shows while it loads or when it cannot.
    function placeholderOption(kind, entityType, el) {
        var names = typeNames(el, entityType);
        var text = kind === 'unknown' ? WebWayText('Unknown entity type: {0}', entityType)
            : kind === 'loading' ? WebWayText('Loading {0}...', names.plural)
            : WebWayText('Failed to load {0}', names.plural);
        return '<option value="">-- ' + escapeHtml(text) + ' --</option>';
    }

    // The empty option of a loaded picker: "-- Select Article List --" (or "-- Add … --" for a multi picker).
    function emptyOption(verb, entityType, el) {
        var name = typeNames(el, entityType).name;
        var text = verb === 'Add'
            ? (name ? WebWayText('Add {0}', name) : WebWayText('Add'))
            : (name ? WebWayText('Select {0}', name) : WebWayText('Select'));
        return '<option value="">-- ' + escapeHtml(text) + ' --</option>';
    }

    function loadEntityPickerOptions(select, entityType) {
        if (select.dataset.entityPickerLoading) return;
        select.dataset.entityPickerLoading = 'true';

        // The endpoint is resolved server-side from the handler registry (FormEntityPicker), so
        // host content types work without a client-side map.
        var endpoint = pickerEndpoint(select);
        if (!endpoint) {
            select.innerHTML = placeholderOption('unknown', entityType, select);
            select.style.display = '';
            return;
        }

        var currentValue = select.dataset.currentValue || '';
        select.innerHTML = placeholderOption('loading', entityType, select);
        select.style.display = '';

        fetchEntities(endpoint)
            .then(function (entities) {
                var options = emptyOption('Select', entityType, select);
                entities.forEach(function (entity) {
                    var id = entityId(entity);
                    var title = entityTitle(entity);
                    var selected = String(id) === String(currentValue) ? ' selected' : '';
                    options += '<option value="' + escapeHtml(id) + '"' + selected + '>' + escapeHtml(title) + '</option>';
                });
                select.innerHTML = options;
                select.dispatchEvent(new Event('change', { bubbles: true }));
            })
            .catch(function (error) {
                console.error('Error loading entities for ' + entityType + ':', error);
                select.innerHTML = placeholderOption('failed', entityType, select);
            });
    }

    // ─── Multi-select picker ────────────────────────────────────────────────
    function initMultiEntityPicker(container) {
        if (container.dataset.entityPickerInitialized) return;
        container.dataset.entityPickerInitialized = 'true';

        var entityType = container.dataset.entityType;
        var endpoint = pickerEndpoint(container);
        var addSelect = container.querySelector('select.entity-picker-add');
        if (!endpoint) {
            if (addSelect) addSelect.innerHTML = placeholderOption('unknown', entityType, container);
            return;
        }

        container._entityTitles = {};
        if (addSelect) addSelect.innerHTML = placeholderOption('loading', entityType, container);

        fetchEntities(endpoint)
            .then(function (entities) {
                entities.forEach(function (entity) {
                    container._entityTitles[String(entityId(entity))] = entityTitle(entity);
                });

                var options = emptyOption('Add', entityType, container);
                entities.forEach(function (entity) {
                    options += '<option value="' + escapeHtml(entityId(entity)) + '">' + escapeHtml(entityTitle(entity)) + '</option>';
                });
                if (addSelect) addSelect.innerHTML = options;
                renderMultiValues(container);

                if (addSelect) addSelect.addEventListener('change', function () {
                    var value = addSelect.value;
                    if (!value) return;
                    var values = readMultiValues(container);
                    if (values.indexOf(value) < 0) values.push(value);
                    writeMultiValues(container, values);
                    addSelect.value = '';
                });
            })
            .catch(function (error) {
                console.error('Error loading entities for ' + entityType + ':', error);
                if (addSelect) addSelect.innerHTML = placeholderOption('failed', entityType, container);
            });
    }

    function renderMultiValues(container) {
        var list = container.querySelector('.entity-picker-values');
        if (!list) return;

        var values = readMultiValues(container);
        var titles = container._entityTitles || {};
        list.innerHTML = '';

        values.forEach(function (value, index) {
            var item = document.createElement('li');
            item.className = 'entity-picker-value';

            var up = button('↑', WebWayText('Move up'));
            up.disabled = index === 0;
            up.addEventListener('click', function () { move(container, index, -1); });

            var down = button('↓', WebWayText('Move down'));
            down.disabled = index === values.length - 1;
            down.addEventListener('click', function () { move(container, index, 1); });

            var label = document.createElement('span');
            label.textContent = titles[String(value)] || String(value);

            var editBase = container.dataset.modalEditBase;
            if (editBase) {
                var edit = button(WebWayText('Edit'), WebWayText('Edit'));
                edit.className = 'button is-small is-white entity-picker-value-edit';
                edit.dataset.id = value;
                edit.dataset.modalEditBase = editBase;
                item.appendChild(edit);
            }

            var remove = button('×', WebWayText('Remove'));
            remove.addEventListener('click', function () {
                var current = readMultiValues(container);
                current.splice(index, 1);
                writeMultiValues(container, current);
            });

            item.appendChild(up);
            item.appendChild(down);
            item.appendChild(label);
            item.appendChild(remove);
            list.appendChild(item);
        });

        // Model-bound forms post repeated inputs; JSON-bound forms read the single data-prop container.
        container.querySelectorAll('input.entity-picker-value-input').forEach(function (input) { input.remove(); });
        var name = container.dataset.name;
        if (name) {
            values.forEach(function (value, index) {
                var hidden = document.createElement('input');
                hidden.type = 'hidden';
                hidden.className = 'entity-picker-value-input';
                hidden.name = name + '[' + index + ']';
                hidden.value = value;
                container.appendChild(hidden);
            });
        }
    }

    function move(container, from, delta) {
        var values = readMultiValues(container);
        var to = from + delta;
        if (to < 0 || to >= values.length) return;
        var moved = values.splice(from, 1)[0];
        values.splice(to, 0, moved);
        writeMultiValues(container, values);
    }

    function readMultiValues(container) {
        try {
            var parsed = JSON.parse(container.dataset.values || '[]');
            return Array.isArray(parsed) ? parsed.map(String).filter(function (v) { return v; }) : [];
        } catch (e) {
            return [];
        }
    }

    function writeMultiValues(container, values) {
        container.dataset.values = JSON.stringify(values);
        renderMultiValues(container);
    }

    function button(text, label) {
        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'button is-small is-white entity-picker-value-action';
        btn.textContent = text;
        btn.setAttribute('aria-label', label);
        return btn;
    }

    function entityId(entity) {
        return entity.id || entity.Id || '';
    }

    // A list item with a path (pages) shows it, so same-titled items under different parents differ.
    function entityTitle(entity) {
        var id = entityId(entity);
        var title = entity.title || entity.Title || entity.name || entity.Name || id;
        var path = entity.path || entity.Path;
        return path ? title + ' (' + path + ')' : title;
    }

    // A containment picker on an existing item's form asks the list to leave out that item and its
    // descendants (data-exclude-subtree, set by the picker view), which it can't be placed under.
    function pickerEndpoint(el) {
        var endpoint = el.dataset.endpoint;
        if (!endpoint || el.dataset.excludeSubtree !== 'true') return endpoint;

        var form = el.closest('form');
        var nodeInput = form && form.querySelector('input[name="NodeId"]');
        var nodeId = nodeInput ? nodeInput.value : '';
        if (!nodeId || /^0{8}-0{4}-0{4}-0{4}-0{12}$/.test(nodeId)) return endpoint;

        return endpoint + (endpoint.indexOf('?') < 0 ? '?' : '&') + 'excludeSubtreeOf=' + encodeURIComponent(nodeId);
    }

    function serializeDataProps(container) {
        var config = {};
        container.querySelectorAll('[data-prop]').forEach(function (el) {
            var name = el.dataset.prop;
            if (!name) return;

            if (el.classList.contains('entity-picker-multi')) {
                config[name] = readMultiValues(el);
            } else if (el.type === 'checkbox') {
                config[name] = el.checked;
            } else if (el.type === 'number') {
                config[name] = el.value !== '' ? parseFloat(el.value) : null;
            } else if (el.matches('select.entity-picker') && el.dataset.entityPickerLoading === 'true' && !el.value) {
                config[name] = el.dataset.currentValue || null;
            } else {
                config[name] = el.value || null;
            }
        });
        // Inherit mode stores "{Field}@inherit" and clears the field's own id; select mode stores a null
        // binding, so a merge over the stored configuration (the zone editor) drops an old one.
        container.querySelectorAll('.entity-picker-inherit').forEach(function (el) {
            var name = el.dataset.inheritProp;
            if (!name) return;
            var binding = el.dataset.inheritMode === 'inherit' ? readInheritBinding(el) : null;
            config[name + '@inherit'] = binding;
            if (binding) config[name] = null;
        });
        return JSON.stringify(config);
    }

    // Safe in element text and in quoted attribute values (option values are built as value="…").
    function escapeHtml(text) {
        if (text === null || text === undefined) return '';
        return String(text)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    window.WebWayFormComponents = {
        loadEntityPickerOptions: loadEntityPickerOptions,
        serializeDataProps: serializeDataProps,
        readMultiValues: readMultiValues,
        setMultiValues: function (container, values) {
            writeMultiValues(container, values.map(String));
        },
        setMultiTitle: function (container, id, title) {
            container._entityTitles = container._entityTitles || {};
            container._entityTitles[String(id)] = title;
            renderMultiValues(container);
        }
    };
})();
