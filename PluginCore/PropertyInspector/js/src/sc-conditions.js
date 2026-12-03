//// ****************************************************************
// * SC Condition Editor
// * Attribute + operator + value conditions shared by the telemetry keys and the Config key
//// ****************************************************************

(function () {
  const root = globalThis;
  const SCPI = root.SCPI = root.SCPI || {};
  const ui = SCPI.ui = SCPI.ui || {};
  const {el, textInput, selectInput} = ui.form;

  const OPS_NUMBER = [
    ['lt', 'is less than'],
    ['lte', 'is at most'],
    ['gt', 'is greater than'],
    ['gte', 'is at least'],
    ['between', 'is between'],
    ['eq', 'equals'],
    ['neq', 'does not equal']
  ];
  const OPS_EQUALITY = [
    ['eq', 'is'],
    ['neq', 'is not']
  ];
  // Text attributes can also be searched: contains / does not contain the value (case-insensitive).
  const OPS_TEXT = [
    ...OPS_EQUALITY,
    ['contains', 'contains'],
    ['ncontains', 'does not contain']
  ];
  const opsFor = (kind) => kind === 'number' ? OPS_NUMBER : kind === 'text' ? OPS_TEXT : OPS_EQUALITY;

  // getFields(): the attributes ({path, label, group, kind, enumValues}) conditions can test.
  // onChange(): the edited rule changed and must be saved. rerender(): the rule's editor must be built again.
  function create({getFields, onChange, rerender}) {
    const findField = (path) => getFields().find((f) => f.path === path) || null;

    // Makes op/value valid for the attribute's type; works for rules and for conditions.
    function normalize(target, field) {
      const kind = String(field?.kind || '').toLowerCase();
      if (!kind) {
        return;
      }
      const allowed = opsFor(kind).map(([v]) => v);
      if (!allowed.includes(target.op)) {
        target.op = allowed[0];
        target.value = '';
        target.value2 = '';
      }
      if (kind === 'boolean' && target.value !== 'true' && target.value !== 'false') {
        target.value = 'true';
      }
      if (kind === 'enum') {
        const names = (field?.enumValues || []).map((e) => e.name);
        if (!names.includes(target.value)) {
          target.value = names[0] || '';
        }
      }
    }

    function newCondition() {
      return {fieldPath: '', op: 'eq', value: '', value2: ''};
    }

    function attributeSelect(path, onSelect) {
      const fields = getFields();
      const select = el('select', {class: 'pi-rule__select pi-rule__attribute'});
      select.appendChild(el('option', {value: '', text: 'Select attribute...'}));

      const groups = new Map();
      for (const f of fields) {
        if (!groups.has(f.group)) {
          groups.set(f.group, el('optgroup', {label: f.group}));
          select.appendChild(groups.get(f.group));
        }
        groups.get(f.group).appendChild(el('option', {value: f.path, text: f.label}));
      }

      select.value = fields.some((f) => f.path === path) ? path : '';
      select.addEventListener('change', () => onSelect(select.value));
      return select;
    }

    // Operator + value editors for a rule (simple key) or a condition on the given attribute.
    function operatorEditor(target, field) {
      const kind = String(field?.kind || '').toLowerCase();
      const wrap = el('div', {class: 'pi-rule__condition'});

      if (!kind) {
        wrap.appendChild(el('span', {class: 'pi-rule__hint', text: 'Select an attribute first'}));
        return wrap;
      }

      wrap.appendChild(selectInput(opsFor(kind), target.op, (op) => {
        target.op = op;
        onChange();
        rerender();
      }));

      if (kind === 'boolean') {
        wrap.appendChild(selectInput([['true', 'On'], ['false', 'Off']], target.value, (v) => {
          target.value = v;
          onChange();
        }));
      } else if (kind === 'enum') {
        const options = (field?.enumValues || []).map((e) => [e.name, e.label]);
        wrap.appendChild(selectInput(options, target.value, (v) => {
          target.value = v;
          onChange();
        }));
      } else {
        const numeric = kind === 'number';
        wrap.appendChild(el('div', {class: 'pi-rule__value'}, [
          textInput(target.value, 'value', (v) => {
            target.value = v;
            onChange();
          }, numeric ? 'number' : 'text')
        ]));
        if (numeric && target.op === 'between') {
          wrap.appendChild(el('span', {class: 'pi-rule__hint', text: 'and'}));
          wrap.appendChild(el('div', {class: 'pi-rule__value'}, [
            textInput(target.value2, 'value', (v) => {
              target.value2 = v;
              onChange();
            }, 'number')
          ]));
        }
      }

      return wrap;
    }

    // All/any selector plus one row per condition (attribute + operator + value) of `rule`.
    function conditions(rule) {
      rule.conditions = Array.isArray(rule.conditions) ? rule.conditions : [];
      rule.match = rule.match === 'any' ? 'any' : 'all';

      const wrap = el('div', {class: 'pi-rule__conditions'});
      wrap.appendChild(selectInput([['all', 'All of these (AND)'], ['any', 'Any of these (OR)']], rule.match, (m) => {
        rule.match = m;
        onChange();
      }));

      rule.conditions.forEach((condition, index) => {
        const line = el('div', {class: 'pi-rule__condition-row'});

        line.appendChild(attributeSelect(condition.fieldPath, (path) => {
          condition.fieldPath = path;
          condition.value = '';
          condition.value2 = '';
          normalize(condition, findField(path));
          onChange();
          rerender();
        }));
        line.appendChild(operatorEditor(condition, findField(condition.fieldPath)));
        line.appendChild(el('button', {
          class: 'file-picker-clear', type: 'button', title: 'Remove condition', text: 'X',
          onClick: () => {
            rule.conditions.splice(index, 1);
            onChange();
            rerender();
          }
        }));
        wrap.appendChild(line);
      });

      wrap.appendChild(el('button', {
        class: 'pi-button', type: 'button', text: 'Add condition',
        onClick: () => {
          rule.conditions.push(newCondition());
          onChange();
          rerender();
        }
      }));

      return wrap;
    }

    return {find: findField, normalize, newCondition, operatorEditor, conditions};
  }

  ui.conditions = {create};
})();
