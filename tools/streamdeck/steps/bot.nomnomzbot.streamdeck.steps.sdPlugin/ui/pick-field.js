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

// A field with a pick list: search, a page of choices and "More". The plugin asks the bot
// (src/stepOptions.ts). The picked name is saved beside the id, so it shows when the bot is away.
// Uses element(), keySettings() and textInput() from run-step.js.
const SEARCH_WAIT_MS = 300;
const picks = new Map();

const savedValue = (pick) => keySettings().values?.[pick.control.name] ?? "";

const savedName = (pick) => keySettings().names?.[pick.control.name];

/** Keeps the id and its name together; a typed value has no name. */
function savePick(pick, value, name) {
  const field = pick.control.name;
  const names = { ...keySettings().names };
  delete names[field];
  if (name) names[field] = name;
  setSettings({ values: { ...keySettings().values, [field]: value }, names });
}

function choosePick(pick, value, name) {
  savePick(pick, value, name);
  paintPick(pick);
  refreshPicks(pick.control.name);
}

function askOptions(pick, page, value) {
  const step = keySettings().step;
  if (value === undefined) pick.ticket += 1;
  requestFromPlugin({
    type: "listOptions",
    field: pick.control.name,
    ticket: pick.ticket,
    search: pick.search,
    page,
    value,
    controls: step.controls,
    values: keySettings().values ?? {},
  });
}

/** The first page again, and the name of the saved id when it has none. */
function loadPick(pick) {
  askOptions(pick, 1);
  const value = savedValue(pick);
  if (value && !savedName(pick) && !value.includes("{")) askOptions(pick, 1, value);
}

/** Another choice of the step may narrow these lists, so they are asked again. */
function refreshPicks(changedField) {
  for (const [field, pick] of picks) {
    if (field !== changedField) loadPick(pick);
  }
}

function learnName(pick, items) {
  const found = items.find((item) => item.value === savedValue(pick));
  if (found && found.label !== savedName(pick)) savePick(pick, found.value, found.label);
}

function showOptions(message) {
  const pick = picks.get(message.field);
  if (!pick) return;
  if (message.isOldBot) {
    pick.isOldBot = true;
    drawPick(pick);
    return;
  }
  const isNameAnswer = message.value !== undefined;
  if (!isNameAnswer && message.ticket !== pick.ticket) return;

  learnName(pick, message.items);
  if (!isNameAnswer) keepPage(pick, message);
  paintPick(pick);
}

function keepPage(pick, message) {
  pick.notice = message.notice;
  if (message.notice && pick.asking > 1) return;
  pick.items = pick.asking > 1 ? [...pick.items, ...message.items] : message.items;
  pick.page = pick.asking;
  pick.total = message.total;
  pick.hasMore = message.hasMore;
}

function askPage(pick, page) {
  pick.asking = page;
  askOptions(pick, page);
}

function searchSoon(pick, search) {
  pick.search = search.trim();
  clearTimeout(pick.timer);
  pick.timer = setTimeout(() => askPage(pick, 1), SEARCH_WAIT_MS);
  paintPick(pick);
}

// ---- Drawing ----

function button(text, onClick) {
  const created = element("button", { type: "button", textContent: text });
  created.addEventListener("click", onClick);
  return created;
}

function optionOf(item) {
  const about = item.reason ?? item.secondaryText;
  const text = about ? `${item.label} (${about})` : item.label;
  return element("option", { value: item.value, textContent: text, disabled: !!item.reason });
}

function paintPick(pick) {
  const { parts, items, search, total, notice } = pick;
  if (!parts) return;

  const value = savedValue(pick);
  parts.current.textContent = `Chosen: ${savedName(pick) ?? (value || "Not set")}`;
  parts.list.replaceChildren(...items.map(optionOf));
  parts.list.value = value;

  const isTyped = items.some((item) => item.value === search || item.label === search);
  parts.typed.textContent = `Use "${search}"`;
  parts.typed.hidden = search === "" || isTyped;
  parts.more.hidden = !pick.hasMore;
  parts.clear.hidden = pick.control.required || value === "";
  const count = total > items.length ? `Showing ${items.length} of ${total}` : "";
  const isEmpty = search !== "" && items.length === 0 && !notice;
  parts.status.textContent = notice ?? (isEmpty ? "Nothing matches this search." : count);
}

function pickList(pick, id) {
  const { control } = pick;
  const current = element("p", { id: `${id}-current` });
  const search = element("input", { type: "search", value: pick.search, placeholder: "Search" });
  search.id = id;
  search.addEventListener("input", () => searchSoon(pick, search.value));
  const list = element("select", { id: `${id}-list`, size: 6 });
  list.setAttribute("aria-label", control.label);
  list.addEventListener("change", () => {
    const item = pick.items.find((entry) => entry.value === list.value);
    choosePick(pick, item.value, item.label);
  });
  const typed = button("", () => choosePick(pick, pick.search));
  const more = button("More", () => askPage(pick, pick.page + 1));
  const clear = button("Clear this setting", () => choosePick(pick, ""));
  const status = element("p", { id: `${id}-status`, className: "help" });
  status.setAttribute("role", "status");
  pick.parts = { current, list, typed, more, clear, status };
  return [current, search, list, typed, more, status, clear];
}

function modeButton(pick, isTyping) {
  const text = isTyping ? "Choose from the list" : "Type a template";
  return button(text, () => {
    pick.isTyping = !isTyping;
    drawPick(pick);
  });
}

function drawPick(pick) {
  const { control, id, container } = pick;
  const label = control.required ? `${control.label} (required)` : control.label;
  const isTemplate = control.templated && (pick.isTyping ?? savedValue(pick).includes("{"));
  const isTyping = pick.isOldBot || isTemplate;
  pick.parts = null;
  const body = isTyping ? [textInput(pick, id)] : pickList(pick, id);
  const mode = control.templated && !pick.isOldBot ? [modeButton(pick, isTyping)] : [];
  const { help: textContent } = control;
  const help = element("p", { className: "help", textContent, hidden: !textContent });
  const title = element("label", { htmlFor: id, textContent: label });
  container.replaceChildren(title, ...body, ...mode, help);
  paintPick(pick);
}

function drawPickField(control, id) {
  const container = element("div", { className: "field" });
  const pick = {
    control,
    id,
    container,
    search: "",
    ticket: 0,
    page: 1,
    asking: 1,
    items: [],
    total: 0,
    hasMore: false,
    notice: null,
  };
  picks.set(control.name, pick);
  drawPick(pick);
  loadPick(pick);
  return container;
}
