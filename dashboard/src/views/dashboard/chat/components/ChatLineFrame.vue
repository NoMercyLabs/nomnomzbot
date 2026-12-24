<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A normal chat line with a header above it and a highlight behind it. It has the row, the time and the
// picture's place of a message, so every special line starts at the same edge as the messages around it.
import { computed } from 'vue';

import { useTime } from '@/composables/useTime';

import { spacingPadding, type ChatDisplay } from '../chatDisplay';
import type { EventLevel } from '../chatEvents';
import { lineMutedText, lineRadius, lineToneLoud, lineToneWash, type LineTone } from '../lineTone';
import ChatLineHeader from './ChatLineHeader.vue';

const props = withDefaults(
  defineProps<{
    display: ChatDisplay;
    timestamp: string;
    tone?: LineTone;
    compact?: boolean;
    // An event line's importance; a loud one takes the stronger tint and the ring.
    level?: EventLevel;
    // A reward's own color, behind the line instead of the tone's tint.
    tint?: string | null;
  }>(),
  {
    tone: 'neutral',
    compact: false,
    level: undefined,
    tint: null,
  },
);

const wash = computed<string>(() =>
  props.level === 'loud'
    ? lineToneLoud[props.tone]
    : lineToneWash[props.tone]);

// The line height of a plain message, so a special line is as tall as the messages around it.
const frameStyle = computed(() => ({
  '--line-h': '1.5rem',
  backgroundColor: props.tint
    ? `color-mix(in oklab, ${props.tint} 15%, transparent)`
    : undefined,
}));

const labelWeight = computed<string>(() =>
  props.level === 'clear' || props.level === 'loud'
    ? 'font-semibold'
    : 'font-medium');

const clock = useTime();

const stamp = computed<string>(() =>
  props.display.timestamps === '12'
    ? clock.time12(props.timestamp)
    : clock.time24(props.timestamp));

const showTime = computed<boolean>(() =>
  props.display.timestamps !== 'off');
</script>

<template>
  <div class="py-0.5">
    <div
      data-line-frame
      :data-tone="tone"
      class="relative flex gap-2 text-sm leading-(--line-h)"
      :class="[
        lineRadius,
        spacingPadding[display.spacing],
        compact ? 'px-2' : 'px-3',
        wash,
        { 'max-w-[65ch]': display.narrow },
      ]"
      :style="frameStyle"
    >
      <time
        v-if="showTime && display.rows === 'one'"
        class="flex-none tabular-nums"
        :class="lineMutedText"
        :datetime="timestamp"
      >{{ stamp }}</time>
      <span
        v-if="display.avatars"
        data-avatar-place
        aria-hidden="true"
        class="flex-none"
        :class="display.rows === 'two' ? 'mt-0.5 size-9' : 'size-6'"
      />
      <div class="min-w-0 flex-1">
        <!-- A line that says it all in one row draws that row itself, time included. -->
        <slot v-if="$slots.head" name="head" :stamp="display.rows === 'two' && showTime ? stamp : null" />
        <ChatLineHeader v-else-if="$slots.label || (showTime && display.rows === 'two')" :tone="tone">
          <template v-if="$slots.icon" #icon>
            <slot name="icon" />
          </template>
          <template #label>
            <span data-line-label class="text-foreground" :class="labelWeight"><slot name="label" /></span>
          </template>
          <template #meta>
            <slot name="meta" />
            <time
              v-if="showTime && display.rows === 'two'"
              class="tabular-nums"
              :class="lineMutedText"
              :datetime="timestamp"
            >{{ stamp }}</time>
          </template>
        </ChatLineHeader>
        <slot />
      </div>
    </div>
  </div>
</template>
