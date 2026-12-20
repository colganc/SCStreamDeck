//// ****************************************************************
// * Telemetry Display PI Entrypoint
// * Attribute picker + ordered rules (value -> text / image / colors / press action)
//// ****************************************************************

(function () {
  const SCPI = globalThis.SCPI;
  SCPI?.bus?.start?.();

  // Advanced page: rules hold conditions on several attributes (set by SmartKey.html).
  const ADVANCED = globalThis.SCPI_TELEMETRY_ADVANCED === true;

  // Deceleration page: numeric attributes only, plus the estimate options (set by Deceleration.html).
  const DECEL = globalThis.SCPI_TELEMETRY_DECELERATION === true;

  // Travel and Distance pages: no attribute picker; rules are the Unavailable rules and can test the measurement
  // (set by Travel.html and Distance.html).
  const DISTANCE = globalThis.SCPI_TELEMETRY_DISTANCE === true;
  const TRAVEL = globalThis.SCPI_TELEMETRY_TRAVEL === true || DISTANCE;

  // Setting pages (select / decrease / increase): no attribute picker; rules can test the settings (set by Setting.html).
  const SETTING = globalThis.SCPI_TELEMETRY_SETTING === true;

  const SMART_DIAL = globalThis.SCPI_TELEMETRY_SMART_DIAL === true;

  // #region State

  const VJOY_AXES = [['x', 'X'], ['y', 'Y'], ['z', 'Z'], ['rx', 'Rx'], ['ry', 'Ry'], ['rz', 'Rz'], ['slider', 'Slider'], ['dial', 'Dial']];
  const VJOY_AXIS_MODES = [['set', 'Set to'], ['increase', 'Increase by'], ['decrease', 'Decrease by']];
  const VJOY_BUTTON_MODES = [
    ['pulse', 'Pulse (short press)'], ['hold', 'Hold while pressed'], ['toggle', 'Toggle'], ['on', 'Set on'], ['off', 'Set off']
  ];

  const state = {
    fieldPath: '',
    label: '',
    decimals: null,
    abbreviate: false,
    rules: [],
    templates: [],
    flags: [],
    defaultRule: {op: 'always'},
    startRule: {op: 'always'},
    runningRule: {op: 'always'},
    stoppedRule: {op: 'always'},
    armedRule: {op: 'always'},
    recordingRule: {op: 'always'},
    savedRule: {op: 'always'},
    discardedRule: {op: 'always'}
  };

  let activeSmartDialPanel = 'center';
  let smartDialPanels = {left: {}, center: {}, right: {}};
  let smartDialPanelsLoaded = false;
  let smartDialLoadersReady = false;
  const smartDialLoaders = {};

  // Travel and Distance pages: the looks of the states, shown unless an Unavailable rule matches. They keep press actions.
  const TRAVEL_LOOKS = DISTANCE ? [
    {key: 'offRule', id: 'off', title: 'Off (the default; pressing starts counting)', placeholder: '{label}\\n{target}'},
    {key: 'runningRule', id: 'running', title: 'Running (pressing switches it off)', placeholder: 'Running\\n{remaining}'},
    {key: 'alertRule', id: 'alert', title: 'Alert (start braking now; pressing switches it off)', placeholder: 'BRAKE\\n{remaining}'}
  ] : [
    {key: 'startRule', id: 'start', title: 'Start (no measurement yet; pressing starts one)', placeholder: 'Start'},
    {key: 'runningRule', id: 'running', title: 'Running (pressing stops the measurement)', placeholder: '{elapsed}\\n{distance}'},
    {key: 'stoppedRule', id: 'stopped', title: 'Stopped (frozen values; pressing starts a new measurement)', placeholder: '{elapsed}\\n{distance}'}
  ];

  const DISTANCE_TEXT_HINT = 'Use {state}, {distance} (travelled), {remaining}, {target}, {brake} (distance needed to stop now), {label} or {value:attribute.path}; \\n starts a new line.';

  // Deceleration page: looks of the recording states (no conditions and no press actions; the rules keep the press).
  const DECEL_STATES = [
    {key: 'armedRule', id: 'armed', title: 'Armed (waiting for the throttle to be released)', placeholder: 'Armed\\nrelease\\nthrottle'},
    {key: 'recordingRule', id: 'recording', title: 'Recording (the ship is slowing down)', placeholder: 'REC\\n{speed}'},
    {key: 'savedRule', id: 'saved', title: 'Saved (shown for a few seconds after a run was saved)', placeholder: 'Saved\\n{runs}'},
    {key: 'discardedRule', id: 'discarded', title: 'Discarded (shown for a few seconds after a run was dropped)', placeholder: 'Discarded\\n{reason}'}
  ];

  // Attributes the plugin reports plus the pseudo attributes of this page; flags and vJoy values are added for conditions.
  let baseFields = [];
  let vjoyFields = [];
  let fields = [];

  function flagName(flag) {
    return String(flag?.name || '').trim() || '(unnamed)';
  }

  function rebuildFields() {
    const flagFields = ADVANCED
      ? state.flags.map((f) => ({
        path: `flag.${f.id}`, label: flagName(f), group: 'Flags', kind: 'Boolean', isInteger: false, enumValues: null
      }))
      : [];
    fields = baseFields.concat(ADVANCED ? vjoyFields : [], flagFields);
  }

  // Pseudo attributes of the deceleration estimate that rules can test (resolved by the plugin).
  const DECEL_FIELDS = [
    {path: 'deceleration.units', label: 'Estimate (units)', group: 'Deceleration', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'deceleration.time', label: 'Estimate (time, s)', group: 'Deceleration', kind: 'Number', isInteger: false, enumValues: null}
  ];

  // Pseudo attributes of the travel measurement or the distance alert (resolved by the plugin).
  const TRAVEL_FIELDS = DISTANCE ? [
    {
      path: 'distance.state', label: 'State', group: 'Distance', kind: 'Enum', isInteger: false,
      enumValues: [{name: 'OFF', label: 'Off'}, {name: 'RUNNING', label: 'Running'}, {name: 'ALERT', label: 'Alert'}]
    },
    {path: 'distance.meters', label: 'Distance travelled (m)', group: 'Distance', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'distance.remaining', label: 'Distance remaining (m)', group: 'Distance', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'distance.target', label: 'Target distance (m)', group: 'Distance', kind: 'Number', isInteger: false, enumValues: null}
  ] : [
    {
      path: 'travel.state', label: 'State', group: 'Travel', kind: 'Enum', isInteger: false,
      enumValues: [{name: 'IDLE', label: 'Idle'}, {name: 'RUNNING', label: 'Running'}, {name: 'STOPPED', label: 'Stopped'}]
    },
    {path: 'travel.minutes', label: 'Elapsed (min)', group: 'Travel', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'travel.meters', label: 'Distance (m)', group: 'Travel', kind: 'Number', isInteger: false, enumValues: null}
  ];
  // Pseudo attributes of the settings that can be changed while flying (resolved by the plugin).
  const SETTING_FIELDS = [
    {path: 'setting.selected', label: 'Selected setting', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.radar', label: 'RADAR cut-off (s)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.hydrogen_fuel', label: 'H-FUEL level (%)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.quantum_fuel', label: 'Q-FUEL level (%)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.over_speed', label: 'O-SPD over speed (m/s)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.drift_speed', label: 'D-SPD drift speed (m/s)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.distance', label: 'DIST target distance (km)', group: 'Settings', kind: 'Number', isInteger: false, enumValues: null},
    {path: 'setting.sounds', label: 'SOUNDS (1 = on, 0 = off)', group: 'Settings', kind: 'Number', isInteger: true, enumValues: null}
  ];
  let functionOptions = [];
  let functionsLoaded = null;
  let gameActionOptions = [];
  let gameActionsLoaded = null;
  let gameActionsError = '';

  const setters = {};

  // #endregion

  // #region Settings

  function useSetting(key, onLoaded) {
    if (SMART_DIAL) {
      smartDialLoaders[key] = onLoaded;
      return;
    }

    const [get, set] = globalThis.SDPIComponents.useSettings(key);
    setters[key] = set;
    Promise.resolve(get()).then((value) => onLoaded(value)).catch(() => {
    });
  }

  function save(key, value) {
    // Always hand over a copy: the SDPI store ignores writes of the same object reference.
    const copy = value === undefined || value === null ? null : JSON.parse(JSON.stringify(value));
    if (SMART_DIAL) {
      smartDialPanels[activeSmartDialPanel][key] = copy;
      setters.smartDialPanels?.(JSON.parse(JSON.stringify(smartDialPanels)));
      return;
    }

    setters[key]?.(copy);
  }

  function loadSmartDialPanel() {
    if (!SMART_DIAL || !smartDialPanelsLoaded || !smartDialLoadersReady) {
      return;
    }

    const panel = smartDialPanels[activeSmartDialPanel] || {};
    Object.entries(smartDialLoaders).forEach(([key, onLoaded]) => onLoaded(panel[key]));
    document.querySelectorAll('[data-smartdial-panel]').forEach((button) => {
      const selected = button.dataset.smartdialPanel === activeSmartDialPanel;
      button.setAttribute('aria-selected', String(selected));
      button.classList.toggle('pi-button--active', selected);
    });
  }

  function saveRules() {
    save('rules', state.rules);
    save('defaultRule', state.defaultRule);
    if (TRAVEL) {
      TRAVEL_LOOKS.forEach((s) => save(s.key, state[s.key]));
    }
    if (DECEL) {
      DECEL_STATES.forEach((s) => save(s.key, state[s.key]));
    }
  }

  // #endregion

  // #region Helpers

  const {el, row, textInput, selectInput, flashTargetSelect} = SCPI.ui.form;

  // Condition editor shared with the Config page (operators, value editors, all/any conditions).
  const conditionEditor = SCPI.ui.conditions.create({
    getFields: () => fields,
    onChange: () => saveRules(),
    rerender: () => renderRules()
  });
  const {normalize: normalizeForField, newCondition} = conditionEditor;

  function currentField(path = state.fieldPath) {
    return fields.find((f) => f.path === path) || null;
  }

  function fieldKind(path = state.fieldPath) {
    return String(currentField(path)?.kind || '').toLowerCase();
  }

  // #endregion

  // #region Attribute section

  const fieldDropdown = SCPI?.ui?.dropdown?.initDropdown?.({
    rootId: 'fieldDropdown',
    searchEnabled: true,
    minLoadingMs: 0,
    successFlashMs: 100,
    emptyText: 'No matching attributes',
    maxResults: 80,
    getText: (opt) => String(opt?.text ?? ''),
    getValue: (opt) => String(opt?.value ?? ''),
    onSelect: (opt) => selectField(opt.value)
  });
  fieldDropdown?.setLoading?.(true, 'Loading attributes');

  function populateFields(list) {
    const real = Array.isArray(list) ? list : [];
    // Condition editors can test any attribute (and, on the deceleration page, the estimate itself);
    // the primary attribute of the deceleration key must be numeric.
    baseFields = DECEL ? real.concat(DECEL_FIELDS) : TRAVEL ? real.concat(TRAVEL_FIELDS) : SETTING ? real.concat(SETTING_FIELDS) : real;
    rebuildFields();
    const primary = DECEL ? real.filter((f) => String(f.kind).toLowerCase() === 'number') : real;
    fieldDropdown?.setItems?.(primary.map((f) => ({
      value: f.path,
      text: `${f.group} › ${f.label}`
    })));
    fieldDropdown?.setLoading?.(false);
    refreshFieldSummary();
    renderRules();
  }

  function selectField(path) {
    state.fieldPath = path;
    save('fieldPath', path);
    refreshFieldSummary();
    // Operators and value editors depend on the attribute type (simple rules only).
    if (!ADVANCED) {
      state.rules.forEach((rule) => normalizeForField(rule, currentField()));
    }
    saveRules();
    renderRules();
  }

  document.getElementById('fieldClear')?.addEventListener('click', () => selectField(''));

  function refreshFieldSummary() {
    const field = currentField();
    const target = document.getElementById('fieldCurrent');
    if (target) {
      target.textContent = field
        ? `${field.group} › ${field.label}  (${field.kind})`
        : (state.fieldPath ? `${state.fieldPath} (unknown attribute)` : 'No attribute selected');
    }
    const labelInput = document.getElementById('labelInput');
    if (labelInput) {
      labelInput.placeholder = field ? field.label : 'Attribute name';
    }
    const clear = document.getElementById('fieldClear');
    if (clear) {
      clear.disabled = !state.fieldPath;
    }
  }

  const labelInput = document.getElementById('labelInput');
  labelInput?.addEventListener('input', () => {
    state.label = labelInput.value;
    save('label', state.label);
  });

  // Setting keys: the name of the set the key belongs to, and which settings the set cycles through (the
  // Select key of the set decides; empty = all of them).
  const SETTING_CHOICES = [
    ['radar', 'RADAR'], ['hydrogen_fuel', 'H-FUEL'], ['quantum_fuel', 'Q-FUEL'], ['over_speed', 'O-SPD'],
    ['drift_speed', 'D-SPD'], ['distance', 'DIST'], ['decel', 'DECEL'], ['sounds', 'SOUNDS'], ['template_group', 'GROUP'], ['uec', 'UEC']
  ];
  const setNameInput = document.getElementById('setNameInput');
  const settingChecks = document.getElementById('settingChecks');
  const dialTemplateInputs = [
    ['dialLeftTemplate', document.getElementById('dialLeftTemplateInput'), 'LEFT\\n{decrease}'],
    ['dialCenterTemplate', document.getElementById('dialCenterTemplateInput'), '{label}\\n{value}'],
    ['dialRightTemplate', document.getElementById('dialRightTemplateInput'), 'RIGHT\\n{increase}']
  ];
  const dialFormatTemplateInputs = [
    ['dialLeftFormatTemplateId', 'Left turn format', document.getElementById('dialLeftFormatTemplateRow')],
    ['dialCenterFormatTemplateId', 'Center format', document.getElementById('dialCenterFormatTemplateRow')],
    ['dialRightFormatTemplateId', 'Right turn format', document.getElementById('dialRightFormatTemplateRow')]
  ];
  const dialFormatTemplateValues = {};
  let settingIds = null;

  setNameInput?.addEventListener('input', () => {
    save('setName', setNameInput.value.trim() || null);
  });

  dialTemplateInputs.forEach(([key, input]) => {
    input?.addEventListener('input', () => save(key, input.value || null));
  });

  function renderDialFormatTemplateSelectors() {
    dialFormatTemplateInputs.forEach(([key, label, container]) => {
      if (!container) {
        return;
      }
      container.replaceChildren(row(
        label,
        dialFormatTemplateSelect(dialFormatTemplateValues[key], (id) => {
          dialFormatTemplateValues[key] = id || null;
          save(key, dialFormatTemplateValues[key]);
        }),
        "Overrides this panel's text and background colors. Unset colors inherit the active rule; image and flash remain on the dial key face."
      ));
    });
  }

  function renderSettingChecks() {
    if (!settingChecks) {
      return;
    }
    settingChecks.innerHTML = '';
    SETTING_CHOICES.forEach(([id, name]) => {
      const label = document.createElement('label');
      label.style.cssText = 'display:inline-flex;align-items:center;gap:4px;margin:0 12px 4px 0;';
      const box = document.createElement('input');
      box.type = 'checkbox';
      box.checked = !settingIds || settingIds.includes(id);
      box.addEventListener('change', () => {
        const checked = SETTING_CHOICES.map(([c]) => c).filter((c) => (c === id ? box.checked : !settingIds || settingIds.includes(c)));
        if (checked.length === 0) {
          box.checked = true;
          return;
        }
        settingIds = checked.length === SETTING_CHOICES.length ? null : checked;
        save('settingIds', settingIds);
      });
      label.appendChild(box);
      label.appendChild(document.createTextNode(name));
      settingChecks.appendChild(label);
    });
  }

  const distanceKmInput = document.getElementById('distanceKmInput');
  distanceKmInput?.addEventListener('input', () => {
    const parsed = parseFloat(distanceKmInput.value);
    save('distanceKm', Number.isFinite(parsed) && parsed > 0 ? Math.min(10000, parsed) : null);
  });

  const alertSecondsInput = document.getElementById('alertSecondsInput');
  alertSecondsInput?.addEventListener('input', () => {
    const parsed = parseInt(alertSecondsInput.value, 10);
    save('alertSeconds', Number.isFinite(parsed) ? Math.min(600, Math.max(1, parsed)) : null);
  });

  const decimalsInput = document.getElementById('decimalsInput');
  decimalsInput?.addEventListener('input', () => {
    const parsed = parseInt(decimalsInput.value, 10);
    state.decimals = Number.isFinite(parsed) ? Math.min(4, Math.max(0, parsed)) : null;
    save('decimals', state.decimals);
  });

  const abbreviateInput = document.getElementById('abbreviateInput');
  abbreviateInput?.addEventListener('change', () => {
    state.abbreviate = abbreviateInput.checked;
    save('abbreviate', state.abbreviate);
  });

  // Deceleration options: window, output, rounding steps and unit suffix.
  const decelInputs = {
    windowMs: document.getElementById('decelWindow'),
    output: document.getElementById('decelOutput'),
    unitsRounding: document.getElementById('decelUnitsRounding'),
    unitsDivisor: document.getElementById('decelDivisor'),
    timeRounding: document.getElementById('decelTimeRounding'),
    unit: document.getElementById('decelUnit')
  };

  function readNumber(input, integer) {
    const parsed = integer ? parseInt(input.value, 10) : parseFloat(input.value);
    return Number.isFinite(parsed) && parsed > 0 ? parsed : null;
  }

  function saveDeceleration() {
    state.deceleration = {
      windowMs: readNumber(decelInputs.windowMs, true),
      output: decelInputs.output?.value || 'both',
      unitsRounding: readNumber(decelInputs.unitsRounding, false),
      unitsDivisor: readNumber(decelInputs.unitsDivisor, false),
      timeRounding: readNumber(decelInputs.timeRounding, false),
      unit: decelInputs.unit?.value?.trim() || null
    };
    save('deceleration', state.deceleration);
  }

  function showDeceleration(value) {
    const d = value && typeof value === 'object' ? value : {};
    state.deceleration = d;
    if (decelInputs.windowMs) decelInputs.windowMs.value = d.windowMs ?? '';
    if (decelInputs.output) decelInputs.output.value = d.output || 'both';
    if (decelInputs.unitsRounding) decelInputs.unitsRounding.value = d.unitsRounding ?? '';
    if (decelInputs.unitsDivisor) decelInputs.unitsDivisor.value = d.unitsDivisor ?? '';
    if (decelInputs.timeRounding) decelInputs.timeRounding.value = d.timeRounding ?? '';
    if (decelInputs.unit) decelInputs.unit.value = d.unit ?? '';
  }

  Object.values(decelInputs).forEach((input) => {
    input?.addEventListener('input', saveDeceleration);
    input?.addEventListener('change', saveDeceleration);
  });

  // #endregion

  // #region Rules

  function newRule() {
    if (ADVANCED) {
      return {match: 'all', conditions: [newCondition()]};
    }
    const rule = {op: fieldKind() === 'number' ? 'lt' : 'eq', value: '', value2: ''};
    normalizeForField(rule, currentField());
    return rule;
  }

  function renderRules() {
    const list = document.getElementById('rulesList');
    if (TRAVEL) {
      const looks = TRAVEL_LOOKS.map((s) => ({s, host: document.getElementById(s.key)}));
      if (!list || looks.some((l) => !l.host)) {
        return;
      }

      list.replaceChildren(...state.rules.map((rule, index) => renderRuleCard(rule, index, false)));
      looks.forEach(({s, host}) => host.replaceChildren(renderRuleCard(state[s.key], -1, true, {
        id: s.id, title: s.title, placeholder: s.placeholder, hint: DISTANCE ? DISTANCE_TEXT_HINT + ' Empty = ' + s.placeholder + '.' : undefined
      })));
      return;
    }

    const defaults = document.getElementById('defaultRule');
    if (!list || !defaults) {
      return;
    }

    list.replaceChildren(...state.rules.map((rule, index) => renderRuleCard(rule, index, false)));
    defaults.replaceChildren(renderRuleCard(state.defaultRule, -1, true));

    if (DECEL) {
      DECEL_STATES.forEach((s) => {
        document.getElementById(s.key)?.replaceChildren(renderRuleCard(state[s.key], -1, true, {
          id: s.id,
          title: s.title,
          placeholder: s.placeholder,
          noPress: true,
          hint: 'Use {state}, {speed} (m/s), {runs}, {reason}, {label} or {value:attribute.path}; \\n starts a new line. Empty = '
            + s.placeholder + '.'
        }));
      });
    }
  }

  // `section` (Travel looks) is a card without conditions that still has sound and press actions.
  function renderRuleCard(rule, index, isDefault, section = null) {
    const idPrefix = section ? `rule-${section.id}` : isDefault ? 'rule-default' : `rule-${index}`;
    const title = section ? section.title : isDefault ? 'Default (no rule matches / no data)'
      : TRAVEL ? `Unavailable when (rule ${index + 1})` : `Rule ${index + 1}`;
    const showSound = !isDefault || !!section;
    // Pressing an unavailable key does nothing, so its rules have no press actions.
    const showPress = !(TRAVEL && !section) && !section?.noPress;
    const textPlaceholder = section?.placeholder || (TRAVEL ? 'Unavailable' : null);

    const header = el('div', {class: 'pi-rule__header'}, [el('span', {class: 'pi-rule__title', text: title})]);
    if (!isDefault) {
      const actions = el('div', {class: 'pi-rule__actions'}, [
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Move up', text: '▲', onClick: () => moveRule(index, -1)
        }),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Move down', text: '▼', onClick: () => moveRule(index, 1)
        }),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Remove rule', text: 'X', onClick: () => removeRule(index)
        })
      ]);
      header.appendChild(actions);
    }

    const card = el('div', {class: 'pi-rule'}, [header]);

    if (!isDefault) {
      card.appendChild(row('When', ADVANCED ? renderConditions(rule) : renderCondition(rule)));
    }

    card.appendChild(row('Text', textInput(rule.text, textPlaceholder || (SETTING ? 'key default' : '{label}\\n{value}'), (v) => {
      rule.text = v;
      saveRules();
    }), section?.hint ? section.hint : TRAVEL
      ? (DISTANCE ? DISTANCE_TEXT_HINT + ` Empty = ${textPlaceholder}.`
        : `Use {state}, {elapsed} (min), {distance}, {label} or {value:attribute.path}; \\n starts a new line. Empty = ${textPlaceholder}.`)
      : SETTING
      ? 'Use {value} (with unit), {name}, {change} (what the key does, e.g. "+1 s"), {step}, {unit}, {label} or {value:attribute.path}; \\n starts a new line. Empty = "{label}\\n{value}" on Setting Select, "{change}" on Decrease and Increase.'
      : DECEL
      ? 'Use {units}, {time}, {value} (the selected output), {label} or {value:attribute.path}; \\n starts a new line. Empty = the default for the chosen output.'
      : ADVANCED
        ? 'Use {value}/{label} (display attribute) or {value:attribute.path} for any attribute; {uec_balance} and {uec_change} show the UEC balance and what you earned or lost this session (the line turns green or red); \\n starts a new line.'
        : 'Use {value} and {label}; \\n starts a new line. Empty = "{label}\\n{value}".'));

    card.appendChild(row('Image', el('div', {
      class: 'pi-file-picker', id: `${idPrefix}-image`, 'data-accept': '.png,.jpg,.jpeg,.bmp,.gif',
      'data-placeholder': 'No image', 'data-select-title': 'Select image', 'data-clear-title': 'Clear image'
    })));

    if (showSound) {
      card.appendChild(row('Sound', el('div', {
        class: 'pi-file-picker', id: `${idPrefix}-sound`, 'data-accept': '.wav,.mp3',
        'data-placeholder': 'No sound', 'data-select-title': 'Select audio file', 'data-clear-title': 'Clear audio file'
      }), 'Played once when this rule becomes active.'));
      card.appendChild(row('No replay', textInput(rule.soundCooldownMs, 'off (ms)', (v) => {
        const parsed = parseInt(v, 10);
        rule.soundCooldownMs = Number.isFinite(parsed) && parsed > 0 ? parsed : null;
        saveRules();
      }, 'number'), 'Do not play the sound again until this many ms after it last played, even if the rule becomes active again. Empty = always play.'));
    }

    card.appendChild(row('Template', templateSelect(rule),
      'Colors, image and flash from a shared format template made on the Config key. Anything set on this rule itself overrides the template.'));
    card.appendChild(row('Colors', renderColors(rule)));
    card.appendChild(row('Flash', textInput(rule.flashMs, 'off (ms)', (v) => {
      const parsed = parseInt(v, 10);
      rule.flashMs = Number.isFinite(parsed) && parsed > 0 ? parsed : null;
      saveRules();
    }, 'number'), 'Show the content for this many ms, then hide it for the same time, repeating. Minimum 250. Empty = no flashing.'));
    card.appendChild(row('Flashes', flashTargetSelect(rule, saveRules), 'Which part blinks while flashing. Background and Everything switch to black while off.'));
    card.appendChild(row('Sets flags', renderSetFlags(rule),
      'Flags to switch on or off once when this rule becomes active. Flags are created on the Config key.'));
    if (DISTANCE && section) {
      card.appendChild(row('On activate', renderPressActions(rule, `${idPrefix}-enter`, 'enterActions'),
        'Actions run automatically when the key switches to this look, without a key press.'));
    }
    if (showPress) {
      card.appendChild(row('Press', renderPressAction(rule, idPrefix),
        ADVANCED ? 'Actions run, in order, when the key is pressed while this rule is active.'
          : 'Action run when the key is pressed while this rule is active.'));
    }

    queueMicrotask(() => {
      if (showSound) {
        SCPI?.ui?.filePicker?.createFilePicker?.({
          rootId: `${idPrefix}-sound`,
          placeholderText: 'No sound',
          initialValue: rule.soundPath || '',
          onValueChanged: (path) => {
            rule.soundPath = path || null;
            saveRules();
          }
        });
      }

      SCPI?.ui?.filePicker?.createFilePicker?.({
        rootId: `${idPrefix}-image`,
        placeholderText: 'No image',
        initialValue: rule.imagePath || '',
        onValueChanged: (path) => {
          rule.imagePath = path || null;
          saveRules();
        }
      });
    });

    return card;
  }

  function flagSelect(value, onChange) {
    return selectInput([['', 'Select flag...'], ...state.flags.map((f) => [f.id, flagName(f)])], value || '',
      onChange, 'pi-rule__select pi-rule__attribute');
  }

  // Flags a rule switches when it becomes the active one (applied by the plugin once per activation).
  function renderSetFlags(rule) {
    const wrap = el('div', {class: 'pi-rule__actions-list'});

    if (state.flags.length === 0 && !(rule.setFlags || []).length) {
      wrap.appendChild(el('span', {class: 'pi-rule__hint', text: 'No flags yet. Create them on the Config key.'}));
      return wrap;
    }

    (rule.setFlags || []).forEach((assignment, index) => {
      const line = el('div', {class: 'pi-rule__condition-row'});
      line.appendChild(flagSelect(assignment.flag, (id) => {
        assignment.flag = id || null;
        saveRules();
      }));
      line.appendChild(selectInput([['true', 'On'], ['false', 'Off']], String(assignment.value !== false), (v) => {
        assignment.value = v === 'true';
        saveRules();
      }));
      line.appendChild(el('button', {
        class: 'file-picker-clear', type: 'button', title: 'Remove flag', text: 'X',
        onClick: () => {
          rule.setFlags.splice(index, 1);
          saveRules();
          renderRules();
        }
      }));
      wrap.appendChild(line);
    });

    wrap.appendChild(el('button', {
      class: 'pi-button', type: 'button', text: 'Add flag',
      onClick: () => {
        rule.setFlags = (rule.setFlags || []).concat({flag: null, value: true});
        saveRules();
        renderRules();
      }
    }));

    return wrap;
  }

  function renderCondition(rule) {
    return conditionEditor.operatorEditor(rule, currentField());
  }

  // Advanced rules: all/any selector plus one row per condition (attribute + operator + value).
  function renderConditions(rule) {
    // A rule saved before the deceleration key supported conditions tested the estimate with op/value.
    if (DECEL && !Array.isArray(rule.conditions) && rule.op && rule.op !== 'always') {
      rule.conditions = [{
        fieldPath: state.deceleration?.output === 'time' ? 'deceleration.time' : 'deceleration.units',
        op: rule.op, value: rule.value || '', value2: rule.value2 || ''
      }];
      rule.match = 'all';
      rule.op = 'always';
      rule.value = '';
      rule.value2 = '';
    }

    return conditionEditor.conditions(rule);
  }

  function renderColors(rule, onChange = saveRules) {
    return SCPI.ui.form.colors(rule, onChange);
  }

  function renderPressAction(rule, idPrefix) {
    if (ADVANCED) {
      return renderPressActions(rule, idPrefix);
    }

    const kind = rule.gameAction !== undefined && rule.gameAction !== null ? 'gameAction' : 'function';
    const picker = kind === 'gameAction'
      ? renderGameActionPicker(rule, `${idPrefix}-game-action`, () => saveRules(), true)
      : renderFunctionPicker(rule, `${idPrefix}-function`, () => saveRules());

    return el('div', {class: 'pi-rule__actions-list'}, [
      selectInput([['function', 'Keyboard press'], ['gameAction', 'Telemetry API action']], kind, (next) => {
        rule.function = null;
        rule.gameAction = next === 'gameAction' ? '' : null;
        rule.holdMs = null;
        saveRules();
        renderRules();
      }),
      picker
    ]);
  }

  // Advanced rules: an ordered list of actions, each with an optional delay before it. `prop` is the rule property
  // holding the list: "actions" (run on key press) or "enterActions" (run automatically when the rule becomes active).
  function renderPressActions(rule, idPrefix, prop = 'actions') {
    const onEnter = prop === 'enterActions';
    // A single legacy `function` becomes the first entry of the list.
    if (!Array.isArray(rule[prop])) {
      rule[prop] = !onEnter && (rule.function || rule.gameAction)
        ? [{function: rule.function, gameAction: rule.gameAction, holdMs: rule.holdMs, delayMs: null}]
        : [];
    }
    if (!onEnter) {
      rule.function = null;
      rule.gameAction = null;
      rule.holdMs = null;
    }
    const list = rule[prop];

    const wrap = el('div', {class: 'pi-rule__actions-list'});

    list.forEach((action, index) => {
      const line = el('div', {class: 'pi-rule__action'});

      const header = el('div', {class: 'pi-rule__action-header'}, [
        el('span', {class: 'pi-rule__hint', text: `${index + 1}.`}),
        el('div', {class: 'pi-rule__value'}, [
          textInput(action.delayMs, 'delay (ms)', (v) => {
            const parsed = parseInt(v, 10);
            action.delayMs = Number.isFinite(parsed) && parsed > 0 ? parsed : null;
            saveRules();
          }, 'number')
        ]),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Move up', text: '▲', onClick: () => moveAction(rule, index, -1, prop)
        }),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Move down', text: '▼', onClick: () => moveAction(rule, index, 1, prop)
        }),
        el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Remove action', text: 'X',
          onClick: () => {
            list.splice(index, 1);
            saveRules();
            renderRules();
          }
        })
      ]);

      line.appendChild(header);
      const isFlag = action.flag !== undefined && action.flag !== null;
      const isVJoy = !!action.vjoy;
      const isUrl = action.url !== undefined && action.url !== null;
      const isUecReset = action.uecReset === true;
      const currentKind = isVJoy ? 'vjoy' : isFlag ? 'flag' : isUrl ? 'url' : isUecReset ? 'uecReset' :
        action.gameAction !== undefined && action.gameAction !== null ? 'gameAction' : 'function';
      line.appendChild(selectInput([['function', 'Keyboard press'], ['gameAction', 'Telemetry API action'], ['flag', 'Flag'], ['vjoy', 'vJoy'], ['url', 'Open URL'], ['uecReset', 'Reset UEC count']], currentKind, (kind) => {
        action.function = null;
        action.gameAction = kind === 'gameAction' ? '' : null;
        action.holdMs = null;
        action.flag = kind === 'flag' ? '' : null;
        action.flagMode = kind === 'flag' ? 'toggle' : null;
        action.vjoy = kind === 'vjoy' ? defaultVJoy() : null;
        action.url = kind === 'url' ? '' : null;
        action.uecReset = kind === 'uecReset' ? true : false;
        saveRules();
        renderRules();
      }));
      line.appendChild(isVJoy
        ? renderVJoyAction(action.vjoy)
        : isFlag
          ? renderFlagAction(action)
          : isUrl
            ? renderUrlAction(action)
            : isUecReset
              ? el('span', {class: 'pi-rule__hint', text: 'Restarts the UEC earned/lost count from the current balance.'})
              : currentKind === 'gameAction'
                ? renderGameActionPicker(action, `${idPrefix}-action-${index}-game`, () => saveRules())
              : renderFunctionPicker(action, `${idPrefix}-action-${index}`, () => saveRules(), false));
      wrap.appendChild(line);
    });

    wrap.appendChild(el('button', {
      class: 'pi-button', type: 'button', text: 'Add action',
      onClick: () => {
        list.push({function: null, delayMs: null});
        saveRules();
        renderRules();
      }
    }));

    wrap.appendChild(el('span', {
      class: 'pi-rule__hint',
      text: onEnter
        ? 'Actions run in order, once, whenever this look becomes active, without a key press. Flag, vJoy, Open URL and Reset UEC count actions also work without telemetry.'
        : 'Actions run in order when the key is pressed (a single action without delay can be held). Flag, vJoy, Open URL and Reset UEC count actions also work without telemetry.'
    }));

    return wrap;
  }

  function defaultVJoy() {
    return {device: 1, target: 'axis', axis: 'x', button: null, mode: 'set', value: 50};
  }

  // An action that changes a vJoy virtual joystick (needs the vJoy driver; configure the device with vJoyConf first).
  function renderVJoyAction(vjoy) {
    const isButton = vjoy.target === 'button';
    const wrap = el('div', {class: 'pi-rule__actions-list'});

    wrap.appendChild(el('div', {class: 'pi-rule__condition-row'}, [
      selectInput(Array.from({length: 16}, (_, i) => [String(i + 1), `vJoy device ${i + 1}`]), String(vjoy.device || 1), (v) => {
        vjoy.device = parseInt(v, 10);
        saveRules();
      }),
      selectInput([['axis', 'Axis'], ['button', 'Button']], isButton ? 'button' : 'axis', (target) => {
        vjoy.target = target;
        vjoy.mode = target === 'button' ? 'pulse' : 'set';
        vjoy.value = target === 'button' ? null : 50;
        vjoy.axis = vjoy.axis || 'x';
        vjoy.button = vjoy.button || 1;
        saveRules();
        renderRules();
      })
    ]));

    if (isButton) {
      wrap.appendChild(el('div', {class: 'pi-rule__condition-row'}, [
        textInput(vjoy.button, 'button (1-128)', (v) => {
          const parsed = parseInt(v, 10);
          vjoy.button = Number.isFinite(parsed) && parsed >= 1 && parsed <= 128 ? parsed : null;
          saveRules();
        }, 'number'),
        selectInput(VJOY_BUTTON_MODES, vjoy.mode || 'pulse', (mode) => {
          vjoy.mode = mode;
          saveRules();
        })
      ]));
      return wrap;
    }

    const mode = vjoy.mode || 'set';
    wrap.appendChild(el('div', {class: 'pi-rule__condition-row'}, [
      selectInput(VJOY_AXES, vjoy.axis || 'x', (axis) => {
        vjoy.axis = axis;
        saveRules();
      }),
      selectInput(VJOY_AXIS_MODES, mode, (next) => {
        vjoy.mode = next;
        vjoy.value = next === 'set' ? 50 : 10;
        saveRules();
        renderRules();
      }),
      textInput(vjoy.value, mode === 'set' ? 'position %' : 'step %', (v) => {
        const parsed = parseFloat(v);
        vjoy.value = Number.isFinite(parsed) ? Math.min(100, Math.max(0, parsed)) : null;
        saveRules();
      }, 'number')
    ]));

    return wrap;
  }

  // An action that opens a web page in the default browser; works with or without a ship.
  function renderUrlAction(action) {
    return el('div', {class: 'pi-rule__actions-list'}, [
      el('div', {class: 'pi-rule__condition-row'}, [
        textInput(action.url, 'https://starcitizen.tools/{ship}', (v) => {
          action.url = v.trim();
          saveRules();
        })
      ]),
      el('span', {
        class: 'pi-rule__hint',
        text: 'Can contain {ship}, {class} and {manufacturer} of your ship (empty without a ship; encoded for you). Only http and https addresses are opened; no scheme means https.'
      })
    ]);
  }

  // An action that switches a flag on or off, or toggles it.
  function renderFlagAction(action) {
    return el('div', {class: 'pi-rule__condition-row'}, [
      flagSelect(action.flag, (id) => {
        action.flag = id;
        saveRules();
      }),
      selectInput([['toggle', 'Toggle'], ['on', 'Set on'], ['off', 'Set off']], action.flagMode || 'toggle', (mode) => {
        action.flagMode = mode;
        saveRules();
      })
    ]);
  }

  function moveAction(rule, index, delta, prop = 'actions') {
    const list = rule[prop];
    const target = index + delta;
    if (target < 0 || target >= list.length) {
      return;
    }
    [list[index], list[target]] = [list[target], list[index]];
    saveRules();
    renderRules();
  }

  // Shows the function stored in `target.function` with a clear button and a searchable picker.
  function renderFunctionPicker(target, rootId, onChanged, showClear = true) {
    const nameFor = (value) => functionOptions.find((o) => o.value === value)?.text || value || '';

    const current = el('span', {
      class: 'pi-rule__function', text: target.function ? nameFor(target.function) : 'None'
    });
    const currentRow = el('div', {class: 'pi-rule__press-current'}, [current]);
    if (showClear) {
      currentRow.appendChild(el('button', {
        class: 'file-picker-clear', type: 'button', title: 'Clear press action', text: 'X',
        onClick: () => {
          target.function = null;
          current.textContent = 'None';
          onChanged();
        }
      }));
    }

    const dropdownRoot = el('div', {
      class: 'pi-dropdown', id: rootId, 'data-placeholder': 'Search functions...'
    });

    queueMicrotask(() => {
      const dropdown = SCPI?.ui?.dropdown?.initDropdown?.({
        rootId,
        searchEnabled: true,
        minLoadingMs: 0,
        successFlashMs: 100,
        emptyText: 'No matching functions found',
        maxResults: 50,
        getText: (opt) => String(opt?.text ?? ''),
        getValue: (opt) => String(opt?.value ?? ''),
        getGroup: (opt) => String(opt?.group ?? ''),
        isDisabled: (opt) => !!opt?.disabled,
        onSelect: (opt) => {
          target.function = opt.value;
          current.textContent = opt.text;
          onChanged();
        }
      });

      if (functionsLoaded === false) {
        dropdown?.setLoading?.(true, 'No installation detected. Set custom path.');
      } else if (functionsLoaded === null) {
        dropdown?.setLoading?.(true, 'Loading functions');
      } else {
        dropdown?.setItems?.(functionOptions);
      }
    });

    return el('div', {class: 'pi-rule__press'}, [currentRow, dropdownRoot]);
  }

  function renderGameActionPicker(target, rootId, onChanged, showClear = false) {
    const selected = () => gameActionOptions.find((option) => option.value === target.gameAction);
    const current = el('span', {
      class: 'pi-rule__function',
      text: selected()?.text || target.gameAction || 'Select a game action'
    });
    const currentRow = el('div', {class: 'pi-rule__press-current'}, [current]);
    if (showClear) {
      currentRow.appendChild(el('button', {
        class: 'file-picker-clear', type: 'button', title: 'Clear telemetry action', text: 'X',
        onClick: () => {
          target.gameAction = null;
          target.holdMs = null;
          current.textContent = 'Select a game action';
          onChanged();
        }
      }));
    }

    const dropdownRoot = el('div', {
      class: 'pi-dropdown', id: rootId, 'data-placeholder': 'Search game actions...'
    });
    const wrap = el('div', {class: 'pi-rule__press'}, [currentRow, dropdownRoot]);
    if (selected()?.holdable) {
      wrap.appendChild(textInput(target.holdMs, 'hold duration (ms, max 10000)', (value) => {
        const parsed = parseInt(value, 10);
        target.holdMs = Number.isFinite(parsed) && parsed > 0
          ? Math.min(parsed, 10_000)
          : null;
        onChanged();
      }, 'number'));
    }
    wrap.appendChild(el('span', {
      class: 'pi-rule__hint',
      text: gameActionsLoaded === false
        ? gameActionsError || 'Game actions are unavailable. Check the game and telemetry connection.'
        : 'Triggers through the game telemetry API. Hold duration is optional and available only for holdable actions.'
    }));

    queueMicrotask(() => {
      const dropdown = SCPI?.ui?.dropdown?.initDropdown?.({
        rootId,
        searchEnabled: true,
        minLoadingMs: 0,
        successFlashMs: 100,
        emptyText: 'No matching game actions found',
        maxResults: 80,
        getText: (option) => String(option?.text ?? ''),
        getValue: (option) => String(option?.value ?? ''),
        getGroup: (option) => String(option?.group ?? ''),
        onSelect: (option) => {
          target.gameAction = option.value;
          if (!option.holdable) {
            target.holdMs = null;
          }
          onChanged();
          renderRules();
        }
      });

      if (gameActionsLoaded === null) {
        dropdown?.setLoading?.(true, 'Loading game actions');
      } else if (gameActionsLoaded === false) {
        dropdown?.setLoading?.(true, gameActionsError || 'Game actions unavailable');
      } else {
        dropdown?.setItems?.(gameActionOptions);
      }
    });

    return wrap;
  }

  function moveRule(index, delta) {
    const target = index + delta;
    if (target < 0 || target >= state.rules.length) {
      return;
    }
    [state.rules[index], state.rules[target]] = [state.rules[target], state.rules[index]];
    saveRules();
    renderRules();
  }

  function removeRule(index) {
    state.rules.splice(index, 1);
    saveRules();
    renderRules();
  }

  document.getElementById('addRule')?.addEventListener('click', () => {
    state.rules.push(newRule());
    saveRules();
    renderRules();
  });

  // #endregion

  // #region Functions payload (same message the other keys receive)

  function flattenFunctions(groups) {
    const flat = [];
    for (const group of Array.isArray(groups) ? groups : []) {
      const groupName = group.label || 'Other';
      for (const opt of group.options || []) {
        const bindingType = String(opt.bindingType || '').toLowerCase();
        if (bindingType === 'mouseaxis' || bindingType === 'joystick' || bindingType === 'gamepad') {
          continue;
        }
        const unbound = bindingType === 'unbound';
        flat.push({
          value: opt.value,
          text: opt.text,
          group: groupName,
          unbound,
          disabled: !!opt.disabled && !unbound
        });
      }
    }
    return flat;
  }

  SCPI?.bus?.on?.((payload) => {
    if (Array.isArray(payload?.vjoyFields)) {
      vjoyFields = payload.vjoyFields;
    }

    if (Array.isArray(payload?.telemetryFields)) {
      populateFields(payload.telemetryFields);
    }

    if (payload?.functionsLoaded === true) {
      functionsLoaded = true;
      functionOptions = flattenFunctions(payload.functions);
      renderRules();
    } else if (payload?.functionsLoaded === false) {
      functionsLoaded = false;
      functionOptions = [];
      renderRules();
    }

    if (payload?.gameActionsLoaded === true) {
      gameActionsLoaded = true;
      gameActionsError = '';
      gameActionOptions = (Array.isArray(payload.gameActions) ? payload.gameActions : [])
        .filter((action) => action && typeof action.actionName === 'string')
        .map((action) => ({
          value: action.actionName,
          text: action.actionName,
          group: action.category || '',
          holdable: !!action.holdable
        }));
      renderRules();
    } else if (payload?.gameActionsLoaded === false) {
      gameActionsLoaded = false;
      gameActionsError = String(payload.gameActionsError || '');
      gameActionOptions = [];
      renderRules();
    }
  });

  // #endregion

  // #region Format templates and flags (created on the Config key; kept in the plugin's global settings)

  function templateName(template) {
    return String(template?.name || '').trim() || '(unnamed)';
  }

  function templateSelect(rule) {
    const options = [['', 'None'], ...state.templates.map((t) => [t.id, templateName(t)])];
    return selectInput(options, rule.templateId || '', (id) => {
      rule.templateId = id || null;
      saveRules();
    }, 'pi-rule__select pi-rule__template');
  }

  function dialFormatTemplateSelect(templateId, onSelect) {
    const options = [['', 'Inherit active rule'], ...state.templates.map((t) => [t.id, templateName(t)])];
    return selectInput(options, templateId || '', onSelect, 'pi-rule__select pi-rule__template');
  }

  // Reads one list of the plugin's global settings and calls `onList` now and whenever it changes.
  function watchGlobalList(key, onList) {
    if (!globalThis.SDPIComponents?.useGlobalSettings) {
      return;
    }

    let last = null;
    const apply = (value) => {
      const next = Array.isArray(value) ? value : [];
      const json = JSON.stringify(next);
      if (json !== last) {
        last = json;
        onList(next);
      }
    };

    const [get] = globalThis.SDPIComponents.useGlobalSettings(key, apply);
    Promise.resolve(get()).then(apply).catch(() => {
    });
  }

  watchGlobalList('formatTemplates', (list) => {
    state.templates = list;
    renderRules();
    if (SETTING) {
      renderDialFormatTemplateSelectors();
    }
  });
  watchGlobalList('flags', (list) => {
    state.flags = list;
    rebuildFields();
    renderRules();
  });

  // #endregion

  // #region Startup

  if (SMART_DIAL) {
    const [get, set] = globalThis.SDPIComponents.useSettings('smartDialPanels');
    setters.smartDialPanels = set;
    Promise.resolve(get()).then((value) => {
      const panels = value && typeof value === 'object' ? value : {};
      smartDialPanels = {
        left: panels.left && typeof panels.left === 'object' ? panels.left : {},
        center: panels.center && typeof panels.center === 'object' ? panels.center : {},
        right: panels.right && typeof panels.right === 'object' ? panels.right : {}
      };
      smartDialPanelsLoaded = true;
      loadSmartDialPanel();
    }).catch(() => {
      smartDialPanelsLoaded = true;
      loadSmartDialPanel();
    });

    document.querySelectorAll('[data-smartdial-panel]').forEach((button) => {
      button.addEventListener('click', () => {
        activeSmartDialPanel = button.dataset.smartdialPanel || 'center';
        loadSmartDialPanel();
      });
    });
  }

  useSetting('fieldPath', (v) => {
    state.fieldPath = typeof v === 'string' ? v : '';
    refreshFieldSummary();
    renderRules();
  });
  useSetting('label', (v) => {
    state.label = typeof v === 'string' ? v : '';
    if (labelInput) {
      labelInput.value = state.label;
    }
  });
  useSetting('deceleration', (v) => showDeceleration(v));
  if (DISTANCE) {
    useSetting('distanceKm', (v) => {
      if (distanceKmInput) {
        distanceKmInput.value = Number.isFinite(v) ? String(v) : '';
      }
    });
    useSetting('alertSeconds', (v) => {
      if (alertSecondsInput) {
        alertSecondsInput.value = Number.isFinite(v) ? String(v) : '';
      }
    });
  }
  if (SETTING) {
    useSetting('setName', (v) => {
      if (setNameInput) {
        setNameInput.value = typeof v === 'string' ? v : '';
      }
    });
    useSetting('settingIds', (v) => {
      settingIds = Array.isArray(v) && v.length > 0 ? v : null;
      renderSettingChecks();
    });
    dialTemplateInputs.forEach(([key, input, defaultTemplate]) => {
      useSetting(key, (v) => {
        if (input) {
          input.value = typeof v === 'string' ? v : defaultTemplate;
        }
      });
    });
    dialFormatTemplateInputs.forEach(([key]) => {
      useSetting(key, (v) => {
        dialFormatTemplateValues[key] = typeof v === 'string' ? v : '';
        renderDialFormatTemplateSelectors();
      });
    });
  }
  useSetting('decimals', (v) => {
    state.decimals = Number.isFinite(v) ? v : null;
    if (decimalsInput) {
      decimalsInput.value = state.decimals === null ? '' : String(state.decimals);
    }
  });
  useSetting('abbreviate', (v) => {
    state.abbreviate = v === true;
    if (abbreviateInput) {
      abbreviateInput.checked = state.abbreviate;
    }
  });
  useSetting('rules', (v) => {
    state.rules = Array.isArray(v) ? v : [];
    renderRules();
  });
  useSetting('defaultRule', (v) => {
    state.defaultRule = v && typeof v === 'object' ? v : {op: 'always'};
    state.defaultRule.op = 'always';
    renderRules();
  });
  if (DECEL) {
    DECEL_STATES.forEach((s) => {
      useSetting(s.key, (v) => {
        state[s.key] = v && typeof v === 'object' ? v : {op: 'always'};
        state[s.key].op = 'always';
        renderRules();
      });
    });
  }
  if (TRAVEL) {
    TRAVEL_LOOKS.forEach((s) => {
      useSetting(s.key, (v) => {
        state[s.key] = v && typeof v === 'object' ? v : {op: 'always'};
        state[s.key].op = 'always';
        renderRules();
      });
    });
  }

  if (SMART_DIAL) {
    smartDialLoadersReady = true;
    loadSmartDialPanel();
  }

  SCPI?.ui?.filePicker?.createFilePicker?.({
    rootId: 'audioFilePicker',
    placeholderText: 'No file selected',
    settingsKey: 'clickSoundPath'
  });

  SCPI?.util?.onDocumentReady?.(() => {
    renderRules();
    if (SETTING) {
      renderSettingChecks();
      renderDialFormatTemplateSelectors();
    }
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });

  // #endregion
})();
