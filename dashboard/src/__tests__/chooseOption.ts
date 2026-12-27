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

const press = {
  bubbles: true,
  button: 0,
  pointerType: 'mouse',
} as const;

// Picks one value in a design-system Select (OptionSelect) the way a mouse does.
export async function chooseOption(trigger: string, value: string): Promise<void> {
  Element.prototype.hasPointerCapture = (): boolean => false;
  Element.prototype.releasePointerCapture = (): void => undefined;

  const control = document.body.querySelector<HTMLElement>(trigger)!;

  control.dispatchEvent(new PointerEvent('pointerdown', press));
  control.click();
  await flushPromises();

  const option = document.body.querySelector<HTMLElement>(`[data-option="${value}"]`)!;

  option.dispatchEvent(new PointerEvent('pointerup', press));
  option.click();
  await flushPromises();
}
