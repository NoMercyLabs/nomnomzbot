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

// Works the sort menu of a list (ListSort) the way a person does. `within` is the part of the page that holds the
// list; the open menu itself hangs under the body.
async function openMenu(within: ParentNode): Promise<void> {
  within.querySelector<HTMLElement>('[data-list-sort]')!.click();
  await flushPromises();
}

function keyItems(): HTMLElement[] {
  return [...document.body.querySelectorAll<HTMLElement>('[data-list-sort-key]')];
}

const textOf = (element: HTMLElement): string => element.textContent.trim();

// The keys the menu offers, in their order. The menu is closed again, so the next step can open it.
export async function sortKeys(within: ParentNode = document.body): Promise<string[]> {
  await openMenu(within);
  const labels: string[] = keyItems().map(textOf);
  await openMenu(within);

  return labels;
}

export async function chooseSort(label: string, within: ParentNode = document.body): Promise<void> {
  await openMenu(within);
  keyItems().find((item) => textOf(item) === label)!.click();
  await flushPromises();
}

export async function flipSort(within: ParentNode = document.body): Promise<void> {
  await openMenu(within);
  document.body.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
  await flushPromises();
}
