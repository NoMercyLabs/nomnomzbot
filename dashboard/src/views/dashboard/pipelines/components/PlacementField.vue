<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Where a thing shows on stream: a box on a 1920 x 1080 picture that is dragged to move and pulled by a corner
// or edge to resize, with the four numbers under it. An empty number means centered, or the widget's own size.
import { computed, ref, useId, useTemplateRef } from 'vue';

import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { keysOf, oneOf } from '@/lib/array';
import { wholeCanvas } from '@/lib/canvas/box';
import { HANDLE_CURSORS, handlePoint, HANDLES, type Handle, snapResize } from '@/lib/canvas/resize';
import { type Box, NO_PADDING, snapMove } from '@/lib/canvas/snap';
import { useCanvasView } from '@/lib/canvas/useCanvasView';
import { usePointerGesture, type GestureStep } from '@/lib/canvas/usePointerGesture';
import type { JsonValue } from '@/lib/json';

import type { FieldRow } from './stepFields';

const props = defineProps<{ rows: FieldRow[] }>();
const emit = defineEmits<{ change: [written: Record<string, JsonValue | undefined>] }>();

const STREAM = {
  width: 1920,
  height: 1080,
} as const;
// The size the Media Pop widget starts with; the preview needs one while the numbers are empty.
const DEFAULT_SIZE = { width: 480, height: 270 } as const;
const SNAP = 24;
const STREAM_ITEM = wholeCanvas(STREAM);
const STEPS = {
  ArrowLeft: { x: -1, y: 0 },
  ArrowRight: { x: 1, y: 0 },
  ArrowUp: { x: 0, y: -1 },
  ArrowDown: { x: 0, y: 1 },
} as const satisfies Record<string, { x: number; y: number }>;

const id = useId();
const stage = useTemplateRef<HTMLElement>('stage');
const { scale } = useCanvasView(stage, STREAM);

function numberOf(name: string): number | undefined {
  const value = props.rows.find((row) => row.name === name)?.value;

  return typeof value === 'number'
    ? value
    : undefined;
}

// An empty x or y centers the box on that axis, as the widget does.
const centered = (size: number, room: number): number => Math.round((room - size) / 2);

function placedBox() {
  const width = numberOf('width') ?? DEFAULT_SIZE.width;
  const height = numberOf('height') ?? DEFAULT_SIZE.height;

  return {
    x: numberOf('x') ?? centered(width, STREAM.width),
    y: numberOf('y') ?? centered(height, STREAM.height),
    width,
    height,
  } as const satisfies Box;
}

const saved = computed(placedBox);

// The box follows the pointer here and is written once, on release, so one drag is one change to undo.
type Gesture = {
  start: Box;
  handle: Handle | null;
};

const dragged = ref<Box | null>(null);
const box = computed<Box>(() => dragged.value ?? saved.value);

const inside = (value: number, size: number, room: number): number =>
  Math.min(Math.max(0, value), Math.max(0, room - size));

function moved(start: Box, dx: number, dy: number) {
  const snapped = snapMove({ box: start, padding: NO_PADDING }, dx, dy, [STREAM_ITEM], SNAP);

  return {
    ...start,
    x: inside(start.x + snapped.dx, start.width, STREAM.width),
    y: inside(start.y + snapped.dy, start.height, STREAM.height),
  } as const satisfies Box;
}

function follow(current: Gesture, step: GestureStep): void {
  const dx = Math.round(step.dx);
  const dy = Math.round(step.dy);

  dragged.value = current.handle === null
    ? moved(current.start, dx, dy)
    : snapResize({
      start: current.start,
      handle: current.handle,
      dx,
      dy,
      keepAspect: !step.shift,
      targets: [STREAM_ITEM],
      threshold: SNAP,
    }).box;
}

function release(current: Gesture): void {
  const result = dragged.value;

  dragged.value = null;

  if (!result) return;

  emit('change', current.handle === null
    ? { x: result.x, y: result.y }
    : { ...result });
}

const gesture = usePointerGesture<Gesture>(scale, { move: follow, end: release });

function press(event: PointerEvent, handle: Handle | null): void {
  if (event.button !== 0) return;

  gesture.start(event, { start: saved.value, handle });
}

function nudge(event: KeyboardEvent): void {
  const arrow = oneOf(keysOf(STEPS), event.key);

  if (!arrow) return;

  event.preventDefault();

  const step = STEPS[arrow];
  const by = event.shiftKey
    ? 10
    : 1;

  emit('change', {
    x: inside(saved.value.x + step.x * by, saved.value.width, STREAM.width),
    y: inside(saved.value.y + step.y * by, saved.value.height, STREAM.height),
  });
}

function typed(name: string, event: Event): void {
  const raw = (event.target as HTMLInputElement).value;

  emit('change', {
    [name]: raw.trim() === ''
      ? undefined
      : Number(raw),
  });
}

function reset(): void {
  const emptied = props.rows.map((row) => [row.name, undefined]);

  emit('change', Object.fromEntries(emptied));
}

const changed = computed(() => props.rows.some((row) => row.value !== undefined));

const percent = (value: number, of: number): string => `${(value / of) * 100}%`;

const boxStyle = computed(() => ({
  left: percent(box.value.x, STREAM.width),
  top: percent(box.value.y, STREAM.height),
  width: percent(box.value.width, STREAM.width),
  height: percent(box.value.height, STREAM.height),
}));

function handleStyle(handle: Handle): Record<string, string> {
  const whole = {
    x: 0,
    y: 0,
    width: 100,
    height: 100,
  };
  const point = handlePoint(whole, handle);

  return {
    left: `${point.x}%`,
    top: `${point.y}%`,
    cursor: HANDLE_CURSORS[handle],
  };
}
</script>

<template>
  <div data-placement class="flex flex-col gap-2">
    <div class="flex items-center justify-between gap-2">
      <div class="flex items-center gap-1.5">
        <span class="text-sm font-medium">{{ $t('dashboard.pipelines.workbench.inspector.placement') }}</span>
        <FieldInfo>{{ $t('dashboard.pipelines.workbench.inspector.placementHelp') }}</FieldInfo>
      </div>
      <Button
        v-if="changed"
        data-placement-reset
        type="button"
        variant="ghost"
        size="sm"
        @click="reset"
      >
        {{ $t('dashboard.pipelines.workbench.inspector.placementReset') }}
      </Button>
    </div>
    <div
      ref="stage"
      data-stage
      class="relative aspect-video w-full touch-none overflow-hidden rounded-lg border border-border bg-muted select-none"
    >
      <div
        data-stage-box
        tabindex="0"
        role="application"
        :aria-label="$t('dashboard.pipelines.workbench.inspector.placementBox', { ...box })"
        class="absolute cursor-move rounded-sm border-2 border-primary bg-primary/20 outline-none focus-visible:ring-2 focus-visible:ring-ring"
        :style="boxStyle"
        @pointerdown="press($event, null)"
        @pointermove="gesture.move"
        @pointerup="gesture.end"
        @pointercancel="gesture.end"
        @keydown="nudge"
      >
        <!-- list-order: fixed set of eight resize handles around the box, placed by position -->
        <span
          v-for="handle in HANDLES"
          :key="handle"
          :data-handle="handle"
          aria-hidden="true"
          class="absolute size-3 -translate-1/2 rounded-xs border border-primary bg-background"
          :style="handleStyle(handle)"
          @pointerdown.stop="press($event, handle)"
          @pointermove.stop="gesture.move"
          @pointerup.stop="gesture.end"
          @pointercancel.stop="gesture.end"
        />
      </div>
    </div>
    <div class="grid grid-cols-4 gap-2">
      <!-- list-order: fixed form sequence (x, y, width, height) in the order the schema reads -->
      <Field v-for="row in rows" :key="row.name" :data-step-field="row.name" class="min-w-0 gap-1">
        <FieldLabel :for="`${id}-${row.name}`" class="text-xs text-muted-foreground">
          {{ row.label }}
        </FieldLabel>
        <Input
          :id="`${id}-${row.name}`"
          type="number"
          :model-value="typeof row.value === 'number' ? String(row.value) : ''"
          :placeholder="row.placeholder"
          @change="typed(row.name, $event)"
        />
      </Field>
    </div>
  </div>
</template>
