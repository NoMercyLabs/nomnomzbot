<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useElementSize } from '@vueuse/core';
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { shownLabels, type LabelBox } from './boxLabels';
import CanvasLookView from './CanvasLookView.vue';
import { pickArea, usePaintAreas } from './paintAreas';
import { grabbed, hitsAt, nextHit, type PickBox, type Point } from './pick';
import { HANDLES, handlePoint, snapResize, type Handle } from './resize';
import { NO_PADDING, snapMove, unionBox, type Box, type Guide, type SnapItem } from './snap';
import { isDrawn, type CanvasItem, type CanvasSize, type Placement, type WidgetMove } from './useSceneLayers';

// Items are named by their placement key here; the view turns a key back into a layer selection.
const props = defineProps<{
  // The setup's OBS canvas size.
  canvas: CanvasSize;
  items: readonly CanvasItem[];
  selected: string | null;
  // The items picked together (shift-click), so they can be linked.
  picked: readonly string[];
  placementOf: (item: CanvasItem) => Placement;
  groupOf: (id: string) => string[];
}>();

const emit = defineEmits<{
  select: [id: string];
  pick: [id: string];
  move: [moves: WidgetMove[]];
  resize: [id: string, box: Box];
  // A drag or a resize ended: one undo step.
  commit: [];
}>();

const { t } = useI18n();
const frame = useTemplateRef<HTMLElement>('frame');
const { width, height } = useElementSize(frame);

// The OBS canvas, scaled to fit the card whole.
const scale = computed<number>(() =>
  Math.max(0.05, Math.min(width.value / props.canvas.width, height.value / props.canvas.height)),
);

defineExpose({ scale });

const shown = computed<CanvasItem[]>(() =>
  props.items.filter((item) => props.placementOf(item).visible),
);

// The shown items OBS draws something for: only these paint, take a click, carry a label or snap.
const drawn = computed<CanvasItem[]>(() =>
  shown.value.filter((item) => isDrawn(props.placementOf(item))),
);

function boxOf(placement: Placement) {
  return {
    x: placement.x,
    y: placement.y,
    width: placement.width,
    height: placement.height,
  } as const satisfies Box;
}

function itemOf(item: CanvasItem) {
  const placement = props.placementOf(item);

  return { box: boxOf(placement), padding: placement.padding } as const satisfies SnapItem;
}

const canvasItem = computed<SnapItem>(() => ({ box: {
  x: 0,
  y: 0,
  ...props.canvas,
}, padding: NO_PADDING }));
// Snapping starts within 8 screen pixels at any zoom.
const SNAP_PIXELS: number = 8;

type Drag = {
  startX: number;
  startY: number;
  from: WidgetMove[];
  item: SnapItem;
  targets: SnapItem[];
  // The widgets under the press, smallest first, and the one that was selected before it.
  hits: string[];
  wasSelected: string | null;
  moved: boolean;
};

// A press that travels less than this many screen pixels is a click, not a drag.
const CLICK_PIXELS: number = 3;

const board = useTemplateRef<HTMLElement>('board');

function canvasPoint(event: PointerEvent) {
  const rect = board.value?.getBoundingClientRect();

  return {
    x: (event.clientX - (rect?.left ?? 0)) / scale.value,
    y: (event.clientY - (rect?.top ?? 0)) / scale.value,
  } as const satisfies Point;
}

// A full-screen widget is picked where it draws, so its empty rest never covers what is under it.
const paintAreas = usePaintAreas();

function pickBoxOf(item: CanvasItem): Box {
  const box = boxOf(props.placementOf(item));
  const report = item.look.type === 'widget'
    ? paintAreas.get(item.id)
    : null;

  return pickArea(box, report, props.canvas);
}

const pickBoxes = computed<PickBox[]>(() =>
  drawn.value.map((item) => ({ id: item.id, box: pickBoxOf(item) })),
);

const drag = ref<Drag | null>(null);
const guides = ref<Guide[]>([]);

// The item under the pointer while no gesture runs: its box label shows first.
const hovered = ref<string | null>(null);

function hover(event: PointerEvent): void {
  if (drag.value === null) {
    hovered.value = hitsAt(pickBoxes.value, canvasPoint(event), props.canvas)[0] ?? null;
  }
}

// The poster lines in canvas pixels, as CanvasLookView draws them (text-3xl name, text-2xl kind).
const NAME_SIZE: number = 30;
const KIND_SIZE: number = 24;

const labelBoxes = computed<LabelBox[]>(() =>
  drawn.value.flatMap((item) =>
    item.look.type === 'poster'
      ? [{
          id: item.id,
          box: boxOf(props.placementOf(item)),
          rotation: props.placementOf(item).rotation,
          lines: [
            { text: item.name, size: NAME_SIZE },
            { text: t(`dashboard.visualEditor.poster.${item.look.kind}`), size: KIND_SIZE },
          ],
        }]
      : []),
);

// Stacked boxes never draw two labels on one spot: the selected and hovered boxes name themselves first.
const labeled = computed<Set<string>>(() =>
  shownLabels(labelBoxes.value, [props.selected, hovered.value]),
);

// A unit of linked widgets moves as one box; one widget keeps its own padding for the snap.
function dragItem(members: CanvasItem[]) {
  const [first] = members;

  return members.length === 1 && first
    ? itemOf(first)
    : {
      box: unionBox(members.map((member) => itemOf(member).box)),
      padding: NO_PADDING,
    } as const satisfies SnapItem;
}

function startOf(item: CanvasItem) {
  const placement = props.placementOf(item);

  return {
    id: item.id,
    x: placement.x,
    y: placement.y,
  } as const satisfies WidgetMove;
}

// A press on the canvas is a gesture, never the start of a text selection: a Shift press would otherwise extend
// the page's selection from the last caret across the whole editor.
function startDrag(event: PointerEvent): void {
  event.preventDefault();

  const hits = hitsAt(pickBoxes.value, canvasPoint(event), props.canvas, props.selected);
  const wasSelected = props.selected !== null && hits.includes(props.selected)
    ? props.selected
    : null;
  const id = grabbed(hits, wasSelected);

  if (id === null) return;

  if (event.shiftKey) {
    emit('pick', id);

    return;
  }

  emit('select', id);

  const ids = new Set<string>(props.groupOf(id));
  const members = shown.value.filter((candidate) => ids.has(candidate.id));

  (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);

  drag.value = {
    startX: event.clientX,
    startY: event.clientY,
    from: members.map(startOf),
    item: dragItem(members),
    targets: [canvasItem.value, ...drawn.value.filter((other) => !ids.has(other.id)).map(itemOf)],
    hits,
    wasSelected,
    moved: false,
  };
}

function moveDrag(event: PointerEvent): void {
  const current = drag.value;

  if (current === null) {
    hover(event);

    return;
  }

  const travel = Math.hypot(event.clientX - current.startX, event.clientY - current.startY);

  if (!current.moved && travel < CLICK_PIXELS) return;

  current.moved = true;

  const snapped = snapMove(
    current.item,
    (event.clientX - current.startX) / scale.value,
    (event.clientY - current.startY) / scale.value,
    current.targets,
    SNAP_PIXELS / scale.value,
  );

  guides.value = snapped.guides;

  emit('move', current.from.map((start) => ({
    id: start.id,
    x: start.x + snapped.dx,
    y: start.y + snapped.dy,
  })));
}

// A click on the selected widget that did not drag steps to the next widget under the pointer.
function endDrag(): void {
  const current = drag.value;

  const clicked = current !== null && !current.moved && current.hits.length > 1;

  if (clicked && current.wasSelected !== null) {
    emit('select', nextHit(current.hits, current.wasSelected));
  }

  if (current?.moved) {
    emit('commit');
  }

  drag.value = null;
  guides.value = [];
}

type Resize = {
  id: string;
  handle: Handle;
  startX: number;
  startY: number;
  start: Box;
  targets: SnapItem[];
};

const resizing = ref<Resize | null>(null);

// A handle drag resizes the selected item only; the other items and the canvas are its snap targets.
function startResize(event: PointerEvent, item: CanvasItem, handle: Handle): void {
  event.preventDefault();
  event.stopPropagation();
  (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);

  resizing.value = {
    id: item.id,
    handle,
    startX: event.clientX,
    startY: event.clientY,
    start: boxOf(props.placementOf(item)),
    targets: [canvasItem.value, ...drawn.value.filter((other) => other.id !== item.id).map(itemOf)],
  };
}

// Shift frees a corner's aspect ratio.
function moveResize(event: PointerEvent): void {
  const current = resizing.value;

  if (current === null) return;

  const result = snapResize({
    start: current.start,
    handle: current.handle,
    dx: (event.clientX - current.startX) / scale.value,
    dy: (event.clientY - current.startY) / scale.value,
    keepAspect: !event.shiftKey,
    targets: current.targets,
    threshold: SNAP_PIXELS / scale.value,
  });

  guides.value = result.guides;
  emit('resize', current.id, result.box);
}

function endResize(): void {
  if (resizing.value !== null) {
    emit('commit');
  }

  resizing.value = null;
  guides.value = [];
}

const CURSORS = {
  n: 'ns-resize',
  s: 'ns-resize',
  e: 'ew-resize',
  w: 'ew-resize',
  ne: 'nesw-resize',
  sw: 'nesw-resize',
  nw: 'nwse-resize',
  se: 'nwse-resize',
} as const satisfies Record<Handle, string>;

// The handles keep 10 screen pixels at any zoom.
const handleSize = computed<number>(() => 10 / scale.value);

function handleStyle(placement: Placement, handle: Handle): Record<string, string> {
  const point = handlePoint(boxOf(placement), handle);
  const size = handleSize.value;

  return {
    left: `${point.x - size / 2}px`,
    top: `${point.y - size / 2}px`,
    width: `${size}px`,
    height: `${size}px`,
    borderWidth: thin.value,
    cursor: CURSORS[handle],
  };
}

function px(box: Box): Record<string, string> {
  return {
    left: `${box.x}px`,
    top: `${box.y}px`,
    width: `${box.width}px`,
    height: `${box.height}px`,
  };
}

// An item turns around its top-left corner, as a top-left aligned OBS item does.
function itemStyle(placement: Placement): Record<string, string> {
  return placement.rotation === 0
    ? px(boxOf(placement))
    : { ...px(boxOf(placement)), transform: `rotate(${placement.rotation}deg)` };
}

function contentBox(placement: Placement) {
  return {
    x: placement.x + placement.padding.left,
    y: placement.y + placement.padding.top,
    width: Math.max(0, placement.width - placement.padding.left - placement.padding.right),
    height: Math.max(0, placement.height - placement.padding.top - placement.padding.bottom),
  } as const satisfies Box;
}

// The spot of an item OBS draws nothing for keeps 16 screen pixels at any zoom, centered on its position.
const spotSize = computed<number>(() => 16 / scale.value);

function spotOf(placement: Placement) {
  return {
    x: placement.x,
    y: placement.y,
    width: spotSize.value,
    height: spotSize.value,
  } as const satisfies Box;
}

// The marked items: the selected one, the picked ones, and every item linked to them.
const marked = computed<CanvasItem[]>(() => {
  const ids = new Set<string>(props.picked.flatMap((id) => props.groupOf(id)));

  if (props.selected !== null) {
    for (const id of props.groupOf(props.selected)) {
      ids.add(id);
    }
  }

  return shown.value.filter((item) => ids.has(item.id));
});

function isPrimary(item: CanvasItem): boolean {
  return props.selected === item.id;
}

// The marks keep their screen size at any zoom.
const line = computed<string>(() => `${2 / scale.value}px`);
const thin = computed<string>(() => `${1 / scale.value}px`);
const labelFont = computed<string>(() => `${12 / scale.value}px`);

function guideStyle(guide: Guide): Record<string, string> {
  return guide.axis === 'x'
    ? {
        left: `${guide.position}px`,
        top: `${guide.from}px`,
        height: `${guide.to - guide.from}px`,
        width: thin.value,
      }
    : {
        top: `${guide.position}px`,
        left: `${guide.from}px`,
        width: `${guide.to - guide.from}px`,
        height: thin.value,
      };
}

function gapStyle(guide: Guide): Record<string, string> {
  const place: Record<string, string> = guide.axis === 'x'
    ? { left: `${guide.position}px`, top: `${guide.gapAt}px` }
    : { top: `${guide.position}px`, left: `${guide.gapAt}px` };

  return { ...place, fontSize: labelFont.value };
}
</script>

<template>
  <div ref="frame" class="relative min-h-0 flex-1 overflow-hidden rounded-md select-none" data-ve-canvas-frame>
    <div
      ref="board"
      class="absolute top-1/2 left-1/2 overflow-hidden bg-muted"
      :style="{
        width: `${canvas.width}px`,
        height: `${canvas.height}px`,
        transform: `translate(-50%, -50%) scale(${scale})`,
      }"
      data-ve-canvas
    >
      <!-- The items keep their stacking order always: selecting never lifts one. -->
      <div
        v-for="item in drawn"
        :key="item.id"
        class="absolute origin-top-left"
        :style="itemStyle(placementOf(item))"
        :data-ve-canvas-widget="item.id"
        :data-ve-look="item.look.type"
        :data-ve-selected="isPrimary(item) || undefined"
      >
        <CanvasLookView
          :item="item"
          :placement="placementOf(item)"
          :labeled="labeled.has(item.id)"
        />
      </div>

      <!-- One press layer over every widget: it picks the smallest box under the pointer, so a small widget on
           top of a big one stays reachable. The layers list is the keyboard route to every widget. -->
      <div
        class="absolute inset-0 cursor-move"
        aria-hidden="true"
        data-ve-press
        @pointerdown="startDrag"
        @pointermove="moveDrag"
        @pointerup="endDrag"
        @pointercancel="endDrag"
        @pointerleave="hovered = null"
      />

      <!-- The marks sit in their own layer above every widget and never take a click. -->
      <div class="pointer-events-none absolute inset-0" data-ve-marks>
        <template v-for="widget in marked" :key="widget.id">
          <!-- An item OBS draws nothing for only marks where it sits: dashed, with no box to resize. -->
          <div
            v-if="!isDrawn(placementOf(widget))"
            class="absolute -translate-1/2 border-dashed border-primary"
            :style="{ ...px(spotOf(placementOf(widget))), borderWidth: line }"
            data-ve-mark
            data-ve-undrawn
          />
          <div
            v-else
            class="absolute border-primary"
            :class="isPrimary(widget) ? 'border-solid' : 'border-dashed'"
            :style="{ ...px(boxOf(placementOf(widget))), borderWidth: line }"
            data-ve-mark
          />
          <template v-if="isPrimary(widget) && isDrawn(placementOf(widget))">
            <div
              class="absolute border-dashed border-muted-foreground"
              :style="{ ...px(contentBox(placementOf(widget))), borderWidth: thin }"
              data-ve-content-box
            />
            <!-- The resize handles take the press; the rest of this layer lets it through to the press layer. -->
            <div
              v-for="handle in HANDLES"
              :key="handle"
              class="pointer-events-auto absolute rounded-xs border-primary bg-background"
              :style="handleStyle(placementOf(widget), handle)"
              :data-ve-handle="handle"
              @pointerdown="startResize($event, widget, handle)"
              @pointermove="moveResize"
              @pointerup="endResize"
              @pointercancel="endResize"
            />
          </template>
        </template>
        <template v-for="(guide, index) in guides" :key="index">
          <div class="absolute bg-primary" :style="guideStyle(guide)" data-ve-guide />
          <span
            v-if="guide.gap !== null"
            class="absolute -translate-1/2 rounded-sm bg-primary px-1 text-primary-foreground tabular-nums"
            :style="gapStyle(guide)"
            data-ve-gap
          >{{ $t('dashboard.visualEditor.gap', { gap: guide.gap }) }}</span>
        </template>
      </div>
    </div>
  </div>
</template>
