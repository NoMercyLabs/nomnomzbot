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

// The values behind NomNomz.defineSettings, and the global `field` its form is written with. The overlay SDK and the
// editor preview both run this first. In a Vue widget the values are reactive, so a template or a computed that reads
// settings.speed follows a change on the dashboard by itself.
(function () {
  "use strict";
  function Field(value, choices) { this.value = value; this.choices = choices; }
  function startingAt(value) { return new Field(value); }
  function choosing(value, choices) {
    return new Field(value, Array.isArray(choices) ? choices : Object.keys(choices || {}));
  }
  window.field = {
    toggle: startingAt,
    number: startingAt,
    text: startingAt,
    color: startingAt,
    time: startingAt,
    date: startingAt,
    dateTime: startingAt,
    timeZone: startingAt,
    duration: startingAt,
    list: startingAt,
    group: startingAt,
    json: startingAt,
    select: choosing,
    multiselect: startingAt,
    pick: function () { return new Field(""); },
  };

  // { default: 5, min: 1 }, written like a Vue prop, is the same setting as field.number(5, { min: 1 }).
  function settingOf(one) {
    if (one instanceof Field) return one;
    if (kindOf(one) !== "object" || !("default" in one)) return new Field(one);
    return one.options && !Array.isArray(one.default) ? choosing(one.default, one.options) : new Field(one.default);
  }

  // The older form, { fields: [{ key, type, default }] }, holds no values by name.
  function isFieldList(form) {
    return Array.isArray(form.fields) && form.fields.every(function (one) { return one && typeof one === "object"; });
  }
  function copy(value) { return JSON.parse(JSON.stringify(value)); }

  function kindOf(value) {
    if (value === null) return "nothing";
    return Array.isArray(value) ? "list" : typeof value;
  }

  // A saved value keeps the kind its start value has: an emptied number box gives the start value, "8" gives 8.
  function fit(value, start, choices) {
    if (value === undefined || value === null) return copy(start);
    if (choices) return choices.indexOf(value) < 0 ? start : value;
    // Only a number can start empty.
    var wanted = start === null ? "number" : kindOf(start);
    if (kindOf(value) === wanted) return value;
    if (wanted === "number" && typeof value === "string" && value.trim() && isFinite(value)) return Number(value);
    if (wanted === "boolean" && (value === "true" || value === "false")) return value === "true";
    if (wanted === "string" && typeof value !== "object") return String(value);
    return copy(start);
  }

  // One object for the widget's life, like Vue props: a change updates it in place.
  window.__nnzSettingsValues = function (saved) {
    var start = saved && typeof saved === "object" ? saved : {};
    var values = window.Vue && window.Vue.reactive ? window.Vue.reactive(start) : start;
    var defaults = {};
    var choices = {};

    function fitted(key, value) {
      return key in defaults ? fit(value, defaults[key], choices[key]) : value;
    }
    function fillIn() {
      Object.keys(defaults).forEach(function (key) {
        var value = fitted(key, values[key]);
        if (value !== values[key]) values[key] = value;
      });
    }

    return {
      values: values,
      define: function (form) {
        if (form && typeof form === "object" && !isFieldList(form)) {
          Object.keys(form).forEach(function (key) {
            var setting = settingOf(form[key]);
            if (setting.value !== undefined) defaults[key] = setting.value;
            choices[key] = setting.choices;
          });
          fillIn();
        }
        return values;
      },
      // New values go in before old keys go out, so nothing that reads a setting sees it missing in between.
      apply: function (next) {
        if (next !== values) {
          Object.keys(next).forEach(function (key) { values[key] = fitted(key, next[key]); });
          Object.keys(values).forEach(function (key) {
            if (!(key in next) && !(key in defaults)) delete values[key];
          });
          Object.keys(defaults).forEach(function (key) {
            if (!(key in next)) values[key] = copy(defaults[key]);
          });
        }
        fillIn();
      },
    };
  };
})();
