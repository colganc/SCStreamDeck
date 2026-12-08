//// ****************************************************************
// * Config PI Entrypoint
// * Flags, format templates and template groups shared by the telemetry keys (kept in the plugin's global settings)
//// ****************************************************************

(function () {
  const SCPI = globalThis.SCPI;

  const {el, row, textInput, selectInput, flashTargetSelect, colors} = SCPI.ui.form;

  const state = {flags: [], templates: [], groups: [], rules: [], defaultGroup: ''};
  let defaultGroupSetter = null;
  const stateKeys = {flags: 'flags', formatTemplates: 'templates', templateGroups: 'groups', templateGroupRules: 'rules'};
  const setters = {};
  let selectedFlagId = '';
  let selectedTemplateId = '';
  let selectedGroupId = '';
  let selectedGroupTemplateId = '';

  function newId() {
    return globalThis.crypto?.randomUUID?.() ?? `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
  }

  function saveList(key) {
    setters[key]?.(JSON.parse(JSON.stringify(state[stateKeys[key]])));
  }

  // Reads one list of the plugin's global settings; later changes are applied unless they are our own edits.
  function useList(key, stateKey, render) {
    if (!globalThis.SDPIComponents?.useGlobalSettings) {
      return;
    }

    const apply = (value) => {
      const next = Array.isArray(value) ? value : [];
      if (JSON.stringify(next) !== JSON.stringify(state[stateKey])) {
        state[stateKey] = next;
        render();
      }
    };

    const [get, set] = globalThis.SDPIComponents.useGlobalSettings(key, apply);
    setters[key] = set;
    Promise.resolve(get()).then(apply).catch(() => {
    });
  }

  function displayName(item) {
    return String(item?.name || '').trim() || '(unnamed)';
  }

  // Toolbar shared by both lists: pick one, create a new one, delete the picked one.
  function renderToolbar(items, selectedId, labels, handlers) {
    const toolbar = el('div', {class: 'pi-rule__condition'}, []);
    if (items.length > 0) {
      toolbar.appendChild(selectInput(items.map((i) => [i.id, displayName(i)]), selectedId, handlers.select,
        'pi-rule__select pi-rule__template'));
    }
    toolbar.appendChild(el('button', {class: 'pi-button', type: 'button', text: labels.add, onClick: handlers.add}));
    if (items.length > 0) {
      toolbar.appendChild(el('button', {
        class: 'file-picker-clear', type: 'button', title: labels.remove, text: 'X', onClick: handlers.remove
      }));
    }
    return toolbar;
  }

  // #region Flags

  function renderFlags() {
    const host = document.getElementById('flags');
    if (!host) {
      return;
    }

    if (!state.flags.some((f) => f.id === selectedFlagId)) {
      selectedFlagId = state.flags[0]?.id || '';
    }
    const selected = state.flags.find((f) => f.id === selectedFlagId);

    const children = [renderToolbar(state.flags, selectedFlagId, {add: 'New flag', remove: 'Delete this flag'}, {
      select: (id) => {
        selectedFlagId = id;
        renderFlags();
      },
      add: () => {
        const flag = {id: newId(), name: `Flag ${state.flags.length + 1}`, defaultValue: false};
        state.flags.push(flag);
        selectedFlagId = flag.id;
        saveList('flags');
        renderFlags();
      },
      remove: () => {
        state.flags = state.flags.filter((f) => f.id !== selectedFlagId);
        saveList('flags');
        renderFlags();
      }
    })];

    if (selected) {
      children.push(row('Name', textInput(selected.name, 'Flag name', (v) => {
        selected.name = v;
        saveList('flags');
      })));
      children.push(row('Starts', selectInput([['false', 'Off'], ['true', 'On']], String(!!selected.defaultValue), (v) => {
        selected.defaultValue = v === 'true';
        saveList('flags');
      }), 'Value of the flag when the plugin starts. Flag values are not saved: they return to this value when the plugin restarts.'));
    } else {
      children.push(el('span', {
        class: 'pi-rule__hint',
        text: 'No flags yet. A flag is an on/off switch that rules can set and test, for example a master warning or "preflight done".'
      }));
    }

    host.replaceChildren(...children);
  }

  // Name edits are applied when the field loses focus so the list is not rebuilt on every keystroke.
  document.getElementById('flags')?.addEventListener('change', (event) => {
    if (event.target?.matches?.('input[type="text"]')) {
      renderFlags();
      rebuildFields();
      renderGroupRules();
    }
  });

  // #endregion

  // #region Format templates

  // Edits a list of templates: used for the main templates and for the templates of a group.
  // options: items (edited in place), selectedId() / select(id), save(), rerender(), imageId, empty (text),
  // hint(template) (optional note shown under the name)
  function renderTemplateEditor(host, options) {
    const {items, save, rerender, imageId} = options;
    if (!items.some((t) => t.id === options.selectedId())) {
      options.select(items[0]?.id || '');
    }
    const selected = items.find((t) => t.id === options.selectedId());

    const children = [renderToolbar(items, options.selectedId(), {add: 'New template', remove: 'Delete this template'}, {
      select: (id) => {
        options.select(id);
        rerender();
      },
      add: () => {
        const template = {id: newId(), name: `Template ${items.length + 1}`};
        items.push(template);
        options.select(template.id);
        save();
        rerender();
      },
      remove: () => {
        const index = items.findIndex((t) => t.id === options.selectedId());
        if (index >= 0) {
          items.splice(index, 1);
        }
        save();
        rerender();
      }
    })];

    if (selected) {
      children.push(row('Name', textInput(selected.name, 'Template name', (v) => {
        selected.name = v;
        save();
      })));
      if (options.hint?.(selected)) {
        children.push(el('span', {class: 'pi-rule__hint', text: options.hint(selected)}));
      }
      children.push(row('Colors', colors(selected, save)));
      children.push(row('Image', el('div', {
        class: 'pi-file-picker', id: imageId, 'data-accept': '.png,.jpg,.jpeg,.bmp,.gif',
        'data-placeholder': 'No image', 'data-select-title': 'Select image', 'data-clear-title': 'Clear image'
      })));
      children.push(row('Flash', textInput(selected.flashMs, 'off (ms)', (v) => {
        const parsed = parseInt(v, 10);
        selected.flashMs = Number.isFinite(parsed) && parsed > 0 ? parsed : null;
        save();
      }, 'number'), 'Show then hide for this many ms each (minimum 250). Empty = no flashing.'));
      children.push(row('Flashes', flashTargetSelect(selected, save),
        'Which part blinks while flashing. Background and Everything switch to black while off.'));
    } else {
      children.push(el('span', {class: 'pi-rule__hint', text: options.empty}));
    }

    host.replaceChildren(...children);

    if (selected) {
      queueMicrotask(() => {
        SCPI?.ui?.filePicker?.createFilePicker?.({
          rootId: imageId,
          placeholderText: 'No image',
          initialValue: selected.imagePath || '',
          onValueChanged: (path) => {
            selected.imagePath = path || null;
            save();
          }
        });
      });
    }
  }

  function renderTemplates() {
    const host = document.getElementById('templates');
    if (!host) {
      return;
    }

    renderTemplateEditor(host, {
      items: state.templates,
      selectedId: () => selectedTemplateId,
      select: (id) => {
        selectedTemplateId = id;
      },
      save: () => saveList('formatTemplates'),
      rerender: () => {
        renderTemplates();
        renderGroups();
      },
      imageId: 'template-image',
      empty: 'No templates yet. A template bundles colors, image and flash so rules can share one look.'
    });
  }

  document.getElementById('templates')?.addEventListener('change', (event) => {
    if (event.target?.matches?.('input[type="text"]')) {
      renderTemplates();
      renderGroups();
    }
  });

  // #endregion

  // #region Template groups

  function nameKey(item) {
    return String(item?.name || '').trim().toLowerCase();
  }

  function renderGroups() {
    const host = document.getElementById('groups');
    if (!host) {
      return;
    }

    if (!state.groups.some((g) => g.id === selectedGroupId)) {
      selectedGroupId = state.groups[0]?.id || '';
    }
    const selected = state.groups.find((g) => g.id === selectedGroupId);

    const children = [renderToolbar(state.groups, selectedGroupId, {add: 'New group', remove: 'Delete this group'}, {
      select: (id) => {
        selectedGroupId = id;
        renderGroups();
      },
      add: () => {
        const group = {id: newId(), name: `Group ${state.groups.length + 1}`, templates: []};
        state.groups.push(group);
        selectedGroupId = group.id;
        saveList('templateGroups');
        renderGroups();
      },
      remove: () => {
        state.groups = state.groups.filter((g) => g.id !== selectedGroupId);
        saveList('templateGroups');
        renderGroups();
      }
    })];

    if (!selected) {
      children.push(el('span', {
        class: 'pi-rule__hint',
        text: 'No groups yet. A group is a set of templates (for example "Combat" or "Mining") that replaces the templates with the same names while it is active.'
      }));
      host.replaceChildren(...children);
      return;
    }

    selected.templates = Array.isArray(selected.templates) ? selected.templates : [];
    const save = () => saveList('templateGroups');

    children.push(row('Name', textInput(selected.name, 'Group name', (v) => {
      selected.name = v;
      save();
    })));
    children.push(row('Templates', el('button', {
      class: 'pi-button', type: 'button', text: 'Copy main templates', onClick: () => {
        const known = new Set(selected.templates.map(nameKey));
        for (const template of state.templates) {
          if (nameKey(template) && !known.has(nameKey(template))) {
            known.add(nameKey(template));
            selected.templates.push({...JSON.parse(JSON.stringify(template)), id: newId()});
          }
        }
        save();
        renderGroups();
      }
    }), 'Adds a copy of every main template whose name this group does not have yet. Edit the copies to give the group its own look.'));

    const editor = el('div', {id: 'group-templates'}, []);
    children.push(editor);
    host.replaceChildren(...children);

    renderTemplateEditor(editor, {
      items: selected.templates,
      selectedId: () => selectedGroupTemplateId,
      select: (id) => {
        selectedGroupTemplateId = id;
      },
      save,
      rerender: renderGroups,
      imageId: 'group-template-image',
      empty: 'This group has no templates yet. Copy the main templates, or add one with the same name as a main template.',
      hint: (template) => state.templates.some((t) => nameKey(t) === nameKey(template))
        ? ''
        : 'No main template has this name, so this template is not used.'
    });
  }

  document.getElementById('groups')?.addEventListener('change', (event) => {
    if (event.target?.matches?.('input[type="text"]')) {
      renderGroups();
      renderGroupRules();
    }
  });

  // #endregion

  // #region Template group rules

  // Attributes group rules can test: the game's, the calculated and the vJoy ones (sent by the plugin) plus the flags.
  let baseFields = [];
  let vjoyFields = [];
  let fields = [];

  function rebuildFields() {
    fields = baseFields.concat(vjoyFields, state.flags.map((f) => ({
      path: `flag.${f.id}`, label: displayName(f), group: 'Flags', kind: 'Boolean', isInteger: false, enumValues: null
    })));
  }

  const conditionEditor = SCPI.ui.conditions.create({
    getFields: () => fields,
    onChange: () => saveList('templateGroupRules'),
    rerender: () => renderGroupRules()
  });

  function moveGroupRule(index, delta) {
    const target = index + delta;
    if (target < 0 || target >= state.rules.length) {
      return;
    }
    [state.rules[index], state.rules[target]] = [state.rules[target], state.rules[index]];
    saveList('templateGroupRules');
    renderGroupRules();
  }

  function renderGroupRule(rule, index) {
    const header = el('div', {class: 'pi-rule__header'}, [
      el('span', {class: 'pi-rule__title', text: `Rule ${index + 1}`}),
      el('div', {class: 'pi-rule__actions'}, [
        el('button', {class: 'file-picker-clear', type: 'button', title: 'Move up', text: '▲', onClick: () => moveGroupRule(index, -1)}),
        el('button', {class: 'file-picker-clear', type: 'button', title: 'Move down', text: '▼', onClick: () => moveGroupRule(index, 1)}),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Remove rule', text: 'X', onClick: () => {
            state.rules.splice(index, 1);
            saveList('templateGroupRules');
            renderGroupRules();
          }
        })
      ])
    ]);

    const groupOptions = [
      ['', 'Select group...'],
      ['default', 'Default (main templates)'],
      ...state.groups.map((g) => [g.id, displayName(g)])
    ];

    return el('div', {class: 'pi-rule'}, [
      header,
      row('When', conditionEditor.conditions(rule), 'A rule without conditions always matches.'),
      row('Activate', selectInput(groupOptions, rule.group || '', (id) => {
        rule.group = id;
        saveList('templateGroupRules');
      }, 'pi-rule__select pi-rule__template'))
    ]);
  }

  function renderGroupRules() {
    const host = document.getElementById('groupRules');
    if (!host) {
      return;
    }

    const children = state.rules.map(renderGroupRule);
    children.push(el('button', {
      class: 'pi-button', type: 'button', text: 'Add rule',
      onClick: () => {
        state.rules.push({id: newId(), match: 'all', conditions: [conditionEditor.newCondition()], group: ''});
        saveList('templateGroupRules');
        renderGroupRules();
      }
    }));
    const fallbackOptions = [
      ['', 'None (keep the active group)'],
      ['default', 'Default (main templates)'],
      ...state.groups.map((g) => [g.id, displayName(g)])
    ];
    children.push(el('div', {class: 'pi-rule'}, [
      el('div', {class: 'pi-rule__header'}, [el('span', {class: 'pi-rule__title', text: 'Fallback'})]),
      row('No rule matches', selectInput(fallbackOptions, state.defaultGroup || '', (id) => {
        state.defaultGroup = id;
        saveDefaultGroup();
      }, 'pi-rule__select pi-rule__template'),
      'With None, the active group stays as it is and the GROUP setting can switch groups by hand. With a group, the ' +
      'rules decide completely: that group is active whenever no rule matches, and manual switching is undone.')
    ]));
    if (state.groups.length === 0) {
      children.push(el('span', {class: 'pi-rule__hint', text: 'No groups yet. Create them in Template groups above.'}));
    }

    host.replaceChildren(...children);
  }

  function saveDefaultGroup() {
    defaultGroupSetter?.(state.defaultGroup);
  }

  // The optional fallback group is a single value rather than a list.
  function useDefaultGroup() {
    if (!globalThis.SDPIComponents?.useGlobalSettings) {
      return;
    }

    const apply = (value) => {
      const next = typeof value === 'string' ? value : '';
      if (next !== state.defaultGroup) {
        state.defaultGroup = next;
        renderGroupRules();
      }
    };

    const [get, set] = globalThis.SDPIComponents.useGlobalSettings('templateGroupRulesDefault', apply);
    defaultGroupSetter = set;
    Promise.resolve(get()).then(apply).catch(() => {
    });
  }

  // #region This key's look

  const keyLook = {templateId: '', text: ''};
  const keySetters = {};

  function renderKeyLook() {
    const host = document.getElementById('keyLook');
    if (!host) {
      return;
    }

    const known = state.templates.some((t) => t.id === keyLook.templateId);
    const options = [['', 'None'], ...state.templates.map((t) => [t.id, displayName(t)])];
    host.replaceChildren(
      row('Text', textInput(keyLook.text, 'Key text', (value) => {
        keyLook.text = value;
        keySetters.text?.(value);
      })),
      row('Template', selectInput(options, known ? keyLook.templateId : '', (id) => {
        keyLook.templateId = id;
        keySetters.templateId?.(id);
      }, 'pi-rule__select pi-rule__template'), 'Gives this key the colors, image and flash of a format template.'));
  }

  function useKeySetting(key) {
    if (!globalThis.SDPIComponents?.useSettings) {
      return;
    }

    const apply = (value) => {
      const next = typeof value === 'string' ? value : '';
      if (next !== keyLook[key]) {
        keyLook[key] = next;
        renderKeyLook();
      }
    };

    const [get, set] = globalThis.SDPIComponents.useSettings(key, apply);
    keySetters[key] = set;
    Promise.resolve(get()).then(apply).catch(() => {
    });
  }

  // #endregion

  // The attribute list arrives from the plugin when this page connects.
  SCPI?.bus?.start?.();
  SCPI?.bus?.on?.((payload) => {
    if (Array.isArray(payload?.telemetryFields)) {
      baseFields = payload.telemetryFields;
      vjoyFields = Array.isArray(payload.vjoyFields) ? payload.vjoyFields : [];
      rebuildFields();
      renderGroupRules();
    }
  });

  // #endregion

  // #region Startup

  useList('flags', 'flags', () => {
    renderFlags();
    rebuildFields();
    renderGroupRules();
  });
  useList('formatTemplates', 'templates', () => {
    renderTemplates();
    renderGroups();
    renderKeyLook();
  });
  useList('templateGroups', 'groups', () => {
    renderGroups();
    renderGroupRules();
  });
  useList('templateGroupRules', 'rules', renderGroupRules);
  useDefaultGroup();
  useKeySetting('templateId');
  useKeySetting('text');

  SCPI?.util?.onDocumentReady?.(() => {
    renderKeyLook();
    renderFlags();
    renderTemplates();
    renderGroups();
    renderGroupRules();
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });

  // #endregion
})();
