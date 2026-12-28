<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The first stop of the Tab key on every layout: it stays above the window until it has focus, and moves focus
// past the header and the navigation to the page's <main>. No address change: the router owns the address.
import { Button } from '@/components/ui/button';

// A page brings its own <main> in the public site, so it is looked up at the press, not held.
function toMain(): void {
  const main: HTMLElement | null = document.querySelector('main');

  if (!main) return;

  main.tabIndex = -1;
  main.focus();
}
</script>

<template>
  <Button
    as="a"
    href="#main"
    variant="secondary"
    class="fixed top-2 left-2 z-50 -translate-y-16 focus:translate-y-0"
    data-slot="skip-link"
    @click.prevent="toMain"
  >
    {{ $t('frame.skipToContent') }}
  </Button>
</template>
