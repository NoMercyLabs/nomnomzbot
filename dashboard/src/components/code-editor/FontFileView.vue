<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A font of the project, opened in the editor: a sample in the font, and the CSS line that uses it.
import { computed, onWatcherCleanup, watchEffect } from 'vue';

import { fontFamilyOf } from './font-file';

const props = defineProps<{
  path: string;
  link: string;
}>();

// A name of its own, so a sample never changes the dashboard's text.
const SAMPLE_FAMILY = 'nnz-font-sample';

const css = computed<string>(() => `font-family: '${fontFamilyOf(props.path)}';`);

watchEffect(() => {
  const face = new FontFace(SAMPLE_FAMILY, `url(${JSON.stringify(props.link)})`);

  document.fonts.add(face);

  onWatcherCleanup(() => {
    document.fonts.delete(face);
  });
});
</script>

<template>
  <div class="grid max-w-full justify-items-center gap-4 text-center" data-font-view>
    <p class="m-0 text-4xl wrap-anywhere" :style="{ fontFamily: SAMPLE_FAMILY }">
      {{ $t('codeEditor.labels.fontSample') }}
    </p>
    <code class="text-sm text-muted-foreground select-all">{{ css }}</code>
  </div>
</template>
