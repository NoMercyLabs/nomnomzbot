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

import { flushPromises } from '@vue/test-utils';

// A picker waits 300 ms after the last key before it asks the server.
const SEARCH_WAIT_MS = 350;

// The list opens in a portal, so its rows are found in the body and not inside the field.
export const personOption = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-person-option]');

// Types a name into the PersonPicker inside `picker` and waits for the answer.
export async function searchPerson(picker: string, name: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>(`${picker} [data-person-search]`)!;

  input.value = name;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await new Promise((done) => setTimeout(done, SEARCH_WAIT_MS));
  await flushPromises();
}

export async function pickPerson(picker: string, name: string): Promise<void> {
  await searchPerson(picker, name);
  personOption()!.click();
  await flushPromises();
}
