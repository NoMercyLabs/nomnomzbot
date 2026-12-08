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

// The same script the overlay runs. It puts `field` and the settings maker on the page.
import '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/settings-values.js';

import { reactive } from 'vue';

type Values = Record<string, unknown>;

interface SettingsBox {
  values: Values;
  define: (form: object) => Values;
  apply: (next: Values) => void;
}

interface SettingsWindow {
  __nnzSettingsValues: (saved: Values) => SettingsBox;
}

/** The settings part of `NomNomz`, for a page that draws a system widget itself. */
export function widgetSettingsHost(saved: Values = {}) {
  const maker = window as unknown as SettingsWindow;
  const box = maker.__nnzSettingsValues(reactive(saved));

  return {
    settings: box.values,
    defineSettings: box.define,
    applySettings: box.apply,
  };
}
