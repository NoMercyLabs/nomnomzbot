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

// Ctrl+Enter in a text area goes through its form, like a press on Save, so a wrong value says why under its field.
export function submitForm(event: KeyboardEvent): void {
  if (event.target instanceof HTMLTextAreaElement) {
    event.target.form?.requestSubmit();
  }
}
