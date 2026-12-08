<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// An image, sound or font of the project, opened in the editor: seen or heard instead of its one line of text.
import FontFileView from './FontFileView.vue';
import type { MediaKind } from './media-file';

defineProps<{
  path: string;
  kind: MediaKind;
  // Null when the file points at no stored file.
  link: string | null;
}>();
</script>

<template>
  <div class="grid min-h-0 place-items-center overflow-hidden rounded-md bg-muted p-4" data-media-view>
    <p v-if="link === null" class="m-0 text-sm text-muted-foreground">
      {{ $t('codeEditor.labels.mediaMissing') }}
    </p>
    <img
      v-else-if="kind === 'image'"
      :src="link"
      :alt="path"
      class="max-h-full min-h-0 max-w-full object-contain"
    >
    <FontFileView v-else-if="kind === 'font'" :path="path" :link="link" />
    <audio
      v-else
      :key="link"
      :src="link"
      :aria-label="path"
      controls
      class="w-full max-w-md"
    />
  </div>
</template>
