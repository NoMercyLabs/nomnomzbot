<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The place of the EditorFooter of a page that is one form: a band under the PageBody, always in view.
import PageActionFooter from '@/components/layout/PageActionFooter.vue';

defineProps<{
  // The page's body uses the whole window, so the bar does too.
  wide?: boolean;
}>();
</script>

<template>
  <!-- On a phone the bar moves into the frame's sticky footer; the empty box it leaves behind goes away. -->
  <div
    data-slot="page-save-bar"
    class="shrink-0 border-t border-border bg-background px-6 py-3 empty:hidden"
    :class="wide ? '' : '*:max-w-200'"
  >
    <PageActionFooter><slot /></PageActionFooter>
  </div>
</template>
