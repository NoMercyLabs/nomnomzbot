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

import { ref } from 'vue';

import { isWebAddress } from './chatLinks';

// The images in a chat line's posted html that failed to load. Each one is taken out of the line, so the browser
// never draws its broken-image icon, and its address is kept per fragment to show as a link in its place.
export function useBrokenImages() {
  const addresses = ref<Record<number, string[]>>({});

  function onError(event: Event, at: number): void {
    const image = event.target;

    if (!(image instanceof HTMLImageElement)) return;

    const address = image.getAttribute('src');

    image.remove();

    if (!address || !isWebAddress(address)) return;

    const known = addresses.value[at] ?? [];

    if (known.includes(address)) return;

    addresses.value = {
      ...addresses.value,
      [at]: [...known, address],
    };
  }

  return {
    addresses,
    onError,
  };
}
