<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The named colors Twitch gives everyone, as one radio group. The chosen one wears a ring set off from the
// swatch by the surface color, and a check mark, so it reads on every swatch color and without color vision.
import Check from '~icons/nnz/check';

import type { ChatIdentity } from '@/api/chatIdentity';
import { Spinner } from '@/components/ui/spinner';

const props = defineProps<{
  colors: ChatIdentity['namedColors'];
  current: string | null | undefined;
  disabled: boolean;
  label: string;
  /** The name of the swatch whose pick is on its way. */
  busy?: string;
}>();

const emit = defineEmits<{ pick: [name: string] }>();

function isCurrent(hex: string): boolean {
  return props.current?.toUpperCase() === hex.toUpperCase();
}

function spoken(name: string): string {
  return name.replaceAll('_', ' ');
}
</script>

<template>
  <div
    class="grid grid-cols-[repeat(5,2.75rem)] justify-between gap-y-3 p-1 @lg:justify-start @lg:gap-x-3"
    role="radiogroup"
    :aria-label="label"
  >
    <button
      v-for="named in colors"
      :key="named.name"
      type="button"
      role="radio"
      :aria-checked="isCurrent(named.hex)"
      :aria-label="spoken(named.name)"
      :title="spoken(named.name)"
      :aria-busy="busy === named.name"
      :disabled="disabled"
      class="grid size-11 place-items-center rounded-full border border-border outline-offset-4! transition-shadow disabled:opacity-50"
      :class="isCurrent(named.hex) && 'ring-2 ring-foreground ring-offset-2 ring-offset-card'"
      :style="{ backgroundColor: named.hex }"
      :data-test="`swatch-${named.name}`"
      @click="emit('pick', named.name)"
    >
      <Spinner v-if="busy === named.name" class="size-6 rounded-full bg-background p-1 text-foreground" />
      <Check
        v-else-if="isCurrent(named.hex)"
        data-chosen-mark
        class="size-6 rounded-full bg-background p-1 text-foreground"
        aria-hidden="true"
      />
    </button>
  </div>
</template>
