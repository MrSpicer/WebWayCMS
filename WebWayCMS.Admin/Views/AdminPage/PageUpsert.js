// Page Upsert - Controller picker and dynamic config fields. Loaded after admin.js (WebWayAdmin).
(function () {
    var form = document.getElementById('pageForm');
    var controllerSelect = document.getElementById('ControllerName');
    var viewNameSelect = document.getElementById('ViewName');
    var configArea = document.getElementById('configurationArea');
    var configFields = document.getElementById('configFields');
    var configJsonInput = document.getElementById('ConfigurationJson');

    controllerSelect.addEventListener('change', function () {
        var name = this.value;
        if (name) {
            if (configJsonInput) configJsonInput.value = '{}';
            loadControllerForm(name);
            loadControllerViews(name);
        } else {
            configArea.classList.add('is-hidden');
            configFields.innerHTML = '';
            if (configJsonInput) configJsonInput.value = '{}';
            resetViewNameOptions();
        }
    });

    function loadControllerForm(name) {
        // An existing page names itself, so the settings it may not view or edit are left out or locked.
        var nodeIdInput = form ? form.querySelector('input[name="NodeId"]') : null;
        var nodeId = nodeIdInput ? nodeIdInput.value : '';
        var query = nodeId && !window.WebWayAdmin.isEmptyGuid(nodeId) ? '?itemId=' + encodeURIComponent(nodeId) : '';
        window.WebWayAdmin.fetchText('/wadmin/pages/registry/' + encodeURIComponent(name) + '/form' + query, {
            method: 'POST',
            json: configJsonInput ? configJsonInput.value : '{}',
            fallbackError: 'Failed to load configuration form'
        })
            .then(function (html) {
                configFields.innerHTML = html;
                window.WebWayAdmin.initRichTextEditors(configFields);
                configArea.classList.remove('is-hidden');
                var heading = document.getElementById('configurationHeading');
                if (heading) {
                    heading.textContent = WebWayText('{0} Settings', name);
                }
            })
            .catch(function (err) {
                console.error(err);
                configArea.classList.add('is-hidden');
                configFields.innerHTML = '';
                if (configJsonInput) configJsonInput.value = '{}';
            });
    }

    function loadControllerViews(name) {
        var nodeIdInput = form ? form.querySelector('input[name="NodeId"]') : null;
        var nodeId = nodeIdInput ? nodeIdInput.value : '';
        var query = nodeId && !window.WebWayAdmin.isEmptyGuid(nodeId) ? '?itemId=' + encodeURIComponent(nodeId) : '';
        window.WebWayAdmin.fetchJson('/wadmin/pages/registry/' + encodeURIComponent(name) + '/properties' + query, {
            fallbackError: 'Failed to load available views'
        })
            .then(function (data) {
                var availableViews = data.availableViews || [];
                rebuildViewNameOptions(availableViews);
            })
            .catch(function (err) {
                console.error(err);
                resetViewNameOptions();
            });
    }

    function rebuildViewNameOptions(availableViews) {
        if (!viewNameSelect) return;

        var current = viewNameSelect.value;
        viewNameSelect.innerHTML = '';

        var defaultOption = document.createElement('option');
        defaultOption.value = '';
        defaultOption.textContent = '-- ' + WebWayText('Default') + ' --';
        viewNameSelect.appendChild(defaultOption);

        availableViews.forEach(function (view) {
            var value = typeof view === 'string' ? view : view.value;
            var label = typeof view === 'string' ? view : (view.label || view.value);
            var option = document.createElement('option');
            option.value = value;
            option.textContent = label;
            viewNameSelect.appendChild(option);
        });

        // Preserve the selection if it is still offered; switching page type legitimately
        // invalidates a view name, in which case fall back to the default.
        var values = Array.prototype.map.call(viewNameSelect.options, function (o) { return o.value; });
        viewNameSelect.value = values.indexOf(current) !== -1 ? current : '';
    }

    function resetViewNameOptions() {
        if (!viewNameSelect) return;
        viewNameSelect.value = '';
        rebuildViewNameOptions([]);
    }

    // Collect config values before form submission
    form.addEventListener('submit', function () {
        if (configJsonInput && window.WebWayFormComponents) {
            configJsonInput.value = window.WebWayFormComponents.serializeDataProps(configFields);
        }
    });

    // Load initial form if controller is pre-selected
    if (controllerSelect.value) {
        setTimeout(function () {
            loadControllerForm(controllerSelect.value);
            loadControllerViews(controllerSelect.value);
        }, 0);
    }
})();
