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

type OutsideEvent = CustomEvent<{ originalEvent: Event }>;

// A toast is drawn outside every dialog, so a press on its Undo counts as a press outside and would close the
// dialog. The dialog, sheet and drawer wrappers in components/ui bind this to interact-outside; reka-ui has a
// branch component for this, but does not export it.
export function stayOpenForToast(event: OutsideEvent): void {
  const { target } = event.detail.originalEvent;

  if (target instanceof Element && target.closest('[data-sonner-toaster]')) {
    event.preventDefault();
  }
}
