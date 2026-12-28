// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// The settings of a "Run any step" key. The plugin sends the steps with their form (src/stepList.ts); this page
// only draws them and keeps what the streamer fills in.
const byId = (id) => document.getElementById(id);
let groups = [];

const keySettings = () => piActionInfo.payload?.settings ?? {};

function element(tag, properties = {}, children = []) {
  const created = Object.assign(document.createElement(tag), properties);
  created.append(...children);
  return created;
}

function showText(id, text) {
  byId(id).textContent = text ?? "";
  byId(id).hidden = !text;
}

function requestSteps() {
  requestFromPlugin({ type: "listSteps", chosen: keySettings().step?.type });
}

function saveValue(name, value) {
  setSettings({ values: { ...keySettings().values, [name]: value } });
}

/** A field of a pick list that is typed in: a template, or a bot without pick lists. */
function textInput(pick, id) {
  const { name, placeholder, required } = pick.control;
  const input = element("input", { type: "text", id, placeholder, required });
  input.value = keySettings().values?.[name] ?? "";
  input.addEventListener("input", () => savePick(pick, input.value));
  return input;
}

// ---- The list ----

function matches(group, step, search) {
  return `${group.name} ${step.name} ${step.description} ${step.type}`.toLowerCase().includes(search);
}

function drawList() {
  const search = byId("search").value.trim().toLowerCase();
  const found = groups
    .map((group) => ({ name: group.name, steps: group.steps.filter((step) => matches(group, step, search)) }))
    .filter((group) => group.steps.length > 0);
  const list = byId("step");
  list.replaceChildren(
    ...found.map((group) =>
      element("optgroup", { label: group.name }, group.steps.map((step) => new Option(step.name, step.type))),
    ),
  );
  if (found.length === 0 && groups.length > 0) {
    list.append(element("option", { disabled: true, textContent: "No step matches your search." }));
  }
  list.value = keySettings().step?.type ?? "";
}

function stepOfType(type) {
  return groups.flatMap((group) => group.steps).find((step) => step.type === type);
}

function chooseStep(type) {
  const step = stepOfType(type);
  if (!step) return;
  // A switch is saved as it is shown, so an untouched one runs as "off" and not as the step's own default.
  const switches = step.controls.filter((control) => control.kind === "switch");
  const values = Object.fromEntries(switches.map((control) => [control.name, false]));
  setSettings({ step, values, names: {} });
  showText("notice", null);
  showText("problem", null);
  drawForm();
}

// ---- The form ----

function drawForm() {
  const step = keySettings().step;
  showText("description", step?.description);
  picks.clear();
  byId("form").replaceChildren(...(step?.controls ?? []).map(drawField));
}

function drawField(control, index) {
  const id = `field-${index}`;
  if (control.kind === "pick") return drawPickField(control, id);
  const label = control.required ? `${control.label} (required)` : control.label;
  const help = element("p", { id: `${id}-help`, className: "help", textContent: helpOf(control), hidden: !helpOf(control) });
  if (control.kind === "choices") {
    const boxes = control.options.map((option) => drawOptionBox(control, option));
    return element("fieldset", { className: "field" }, [element("legend", { textContent: label }), ...boxes, help]);
  }

  const input = drawInput(control);
  input.id = id;
  input.setAttribute("aria-describedby", help.id);
  if (control.kind === "switch") {
    return element("div", { className: "field" }, [element("label", { className: "check" }, [input, label]), help]);
  }
  return element("div", { className: "field" }, [element("label", { htmlFor: id, textContent: label }), input, help]);
}

function helpOf(control) {
  if (control.kind === "lines") return `${control.help} Write one on each line.`.trim();
  if (control.kind === "pairs") return `${control.help} Write one "name: value" on each line.`.trim();
  return control.help;
}

function drawInput(control) {
  const saved = keySettings().values?.[control.name];
  if (control.kind === "switch") {
    const input = element("input", { type: "checkbox", checked: saved === true });
    input.addEventListener("input", () => saveValue(control.name, input.checked));
    return input;
  }

  const input = emptyInput(control);
  input.value = saved ?? "";
  input.required = control.required;
  input.addEventListener("input", () => {
    saveValue(control.name, input.value);
    if (control.kind === "choice") refreshPicks(control.name);
  });
  return input;
}

function emptyInput({ kind, options, placeholder }) {
  switch (kind) {
    case "choice":
      return element("select", {}, [
        new Option("Not set", ""),
        ...options.map((option) => new Option(option.label, option.value)),
      ]);
    case "lines":
    case "pairs":
      return element("textarea", { rows: 3, placeholder });
    case "number":
      return element("input", { type: "number", step: "any", placeholder });
    default:
      return element("input", { type: "text", placeholder });
  }
}

function drawOptionBox(control, option) {
  const picked = () => keySettings().values?.[control.name] ?? [];
  const input = element("input", { type: "checkbox", checked: picked().includes(option.value) });
  input.addEventListener("input", () => {
    const others = picked().filter((value) => value !== option.value);
    saveValue(control.name, input.checked ? [...others, option.value] : others);
  });
  return element("label", { className: "check" }, [input, option.label]);
}

// ---- What the plugin tells ----

function showSteps(message) {
  groups = message.groups;
  showText("notice", message.notice);
  showText("problem", message.problem);
  drawList();

  // The bot may have changed the fields of this step since the key was made.
  const saved = keySettings().step;
  const current = stepOfType(saved?.type);
  if (current && JSON.stringify(current) !== JSON.stringify(saved)) {
    setSettings({ step: current });
    drawForm();
  }
}

document.addEventListener("pi:ready", () => {
  drawForm();
  requestSteps();
});
document.addEventListener("pi:message", ({ detail }) => {
  if (detail?.type === "steps") showSteps(detail);
  else if (detail?.type === "pressed") showText("problem", detail.problem);
  else if (detail?.type === "options") showOptions(detail);
  else if (detail?.type === "connected") {
    requestSteps();
    refreshPicks();
  }
});
byId("search").addEventListener("input", drawList);
byId("step").addEventListener("change", (ev) => chooseStep(ev.target.value));
