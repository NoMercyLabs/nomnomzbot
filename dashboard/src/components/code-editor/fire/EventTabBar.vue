<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The bar over an event tab (server index.html #eventBar, editor.js syncEventBar): which event's data this is,
// and Fire, Reset and Close. Fire is off while the text is not JSON; the syntax error is in the problems list.
import CrossIcon from '~icons/nnz/cross';
import LightningIcon from '~icons/nnz/lightning';
import RotateIcon from '~icons/nnz/rotate-left';
import { Button } from '@/components/ui/button';

defineProps<{
  type: string;
  canFire: boolean;
}>();

const emit = defineEmits<{
  fire: [];
  reset: [];
  close: [];
}>();
</script>

<template>
  <div class="flex flex-wrap items-center gap-2 px-2" data-event-bar>
    <h3 class="truncate text-xs font-medium text-foreground" data-event-title>
      {{ $t('codeEditor.labels.previewFireEditing', { type }) }}
    </h3>
    <span class="flex-1 truncate text-xs text-muted-foreground">
      {{ $t('codeEditor.labels.eventFireShortcut') }}
    </span>
    <Button variant="ghost" size="xs" data-event-reset @click="emit('reset')">
      <RotateIcon aria-hidden="true" />
      {{ $t('codeEditor.labels.eventSampleReset') }}
    </Button>
    <Button variant="ghost" size="xs" data-event-close @click="emit('close')">
      <CrossIcon aria-hidden="true" />
      {{ $t('codeEditor.labels.previewFireClose') }}
    </Button>
    <Button
      variant="outline"
      size="xs"
      :disabled-reason="canFire ? undefined : $t('common.off.fixData')"
      data-event-fire
      @click="emit('fire')"
    >
      <LightningIcon aria-hidden="true" />
      {{ $t('codeEditor.labels.previewFireSend') }}
    </Button>
  </div>
</template>
