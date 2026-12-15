<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { boxOf, boxPx, insetBox, wholeCanvas } from '@/lib/canvas/box';
import { gapStyle, guideStyle, handleStyle } from '@/lib/canvas/marks';
import { HANDLES, snapResize, type Handle } from '@/lib/canvas/resize';
import { NO_PADDING, snapMove, unionBox, type Box, type Guide, type SnapItem } from '@/lib/canvas/snap';
import { useCanvasView } from '@/lib/canvas/useCanvasView';
import { usePointerGesture, type GestureStep } from '@/lib/canvas/usePointerGesture';

import { shownLabels, type LabelBox } from './boxLabels';
import CanvasLookView from './CanvasLookView.vue';
import { pickArea, usePaintAreas, type PaintReport } from './paintAreas';
import { grabbed, hitsAt, nextHit, type PickBox, type Point } from './pick';
import { contentLayout, contentStyle, rectInBox } from './sourceFit';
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
  // Whether the person may change this item; one they may not stays selectable but cannot be dragged or resized.
  canEdit: (item: CanvasItem) => boolean;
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

// The OBS canvas, scaled to fit the card whole.
const view = useCanvasView(frame, () => props.canvas);
const { scale } = view;

defineExpose({ scale });

const shown = computed<CanvasItem[]>(() =>
  props.items.filter((item) => props.placementOf(item).visible),
);

// The shown items OBS draws something for: only these paint, take a click, carry a label or snap.
const drawn = computed<CanvasItem[]>(() =>
  shown.value.filter((item) => isDrawn(props.placementOf(item))),
);

function itemOf(item: CanvasItem) {
  const placement = props.placementOf(item);

  return { box: boxOf(placement), padding: placement.padding } as const satisfies SnapItem;
}

const canvasItem = computed<SnapItem>(() => wholeCanvas(props.canvas));
// Snapping starts within 8 screen pixels at any zoom.
const SNAP_PIXELS: number = 8;

// A press on the items moves the unit under it; a press on a handle resizes the selected item.
type Gesture =
  | {
    kind: 'move';
    from: WidgetMove[];
    item: SnapItem;
    targets: SnapItem[];
    // The widgets under the press, smallest first, and the one that was selected before it.
    hits: string[];
    wasSelected: string | null;
  } |
  {
    kind: 'resize';
    id: string;
    handle: Handle;
    start: Box;
    targets: SnapItem[];
  };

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

// The widget page runs at its source size, so what it reports is in source pixels: it is put in the box's pixels first.
function paintedIn(item: CanvasItem, box: Box): PaintReport | null {
  const report = item.look.type === 'widget'
    ? paintAreas.get(item.id)
    : null;
  const fit = props.placementOf(item).fit;
  const layout = fit
    ? contentLayout(box, fit)
    : null;

  if (report === null || layout === null)
    return report;

  return {
    ...rectInBox(report, layout),
    viewWidth: box.width,
    viewHeight: box.height,
  };
}

function pickBoxOf(item: CanvasItem): Box {
  const box = boxOf(props.placementOf(item));

  return pickArea(box, paintedIn(item, box), props.canvas);
}

const pickBoxes = computed<PickBox[]>(() =>
  drawn.value.map((item) => ({ id: item.id, box: pickBoxOf(item) })),
);

const guides = ref<Guide[]>([]);

// The item under the pointer while no gesture runs: its box label shows first.
const hovered = ref<string | null>(null);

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

function moveBy(current: Extract<Gesture, { kind: 'move' }>, step: GestureStep): void {
  const threshold = view.screen(SNAP_PIXELS);
  const snapped = snapMove(current.item, step.dx, step.dy, current.targets, threshold);

  guides.value = snapped.guides;

  emit('move', current.from.map((start) => ({
    id: start.id,
    x: start.x + snapped.dx,
    y: start.y + snapped.dy,
  })));
}

// Shift frees a corner's aspect ratio.
function resizeBy(current: Extract<Gesture, { kind: 'resize' }>, step: GestureStep): void {
  const result = snapResize({
    start: current.start,
    handle: current.handle,
    dx: step.dx,
    dy: step.dy,
    keepAspect: !step.shift,
    targets: current.targets,
    threshold: view.screen(SNAP_PIXELS),
  });

  guides.value = result.guides;
  emit('resize', current.id, result.box);
}

// A click on the selected widget that did not drag steps to the next widget under the pointer. A gesture that
// moved is one undo step.
function ended(current: Gesture, moved: boolean): void {
  const clicked = current.kind === 'move' && !moved && current.hits.length > 1;

  if (clicked && current.wasSelected !== null) {
    emit('select', nextHit(current.hits, current.wasSelected));
  }

  if (moved) {
    emit('commit');
  }

  guides.value = [];
}

const gesture = usePointerGesture<Gesture>(scale, {
  move: (current, step) =>
    current.kind === 'move'
      ? moveBy(current, step)
      : resizeBy(current, step),
  end: ended,
});

function pointerMove(event: PointerEvent): void {
  if (!gesture.move(event)) {
    hovered.value = hitsAt(pickBoxes.value, canvasPoint(event), props.canvas)[0] ?? null;
  }
}

// A Shift press never extends the page's text selection across the editor: the gesture takes the press.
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

  if (!members.every(props.canEdit)) return;

  gesture.start(event, {
    kind: 'move',
    from: members.map(startOf),
    item: dragItem(members),
    targets: [canvasItem.value, ...drawn.value.filter((other) => !ids.has(other.id)).map(itemOf)],
    hits,
    wasSelected,
  });
}

// A handle drag resizes the selected item only; the other items and the canvas are its snap targets.
function startResize(event: PointerEvent, item: CanvasItem, handle: Handle): void {
  event.stopPropagation();

  gesture.start(event, {
    kind: 'resize',
    id: item.id,
    handle,
    start: boxOf(props.placementOf(item)),
    targets: [canvasItem.value, ...drawn.value.filter((other) => other.id !== item.id).map(itemOf)],
  });
}

// The handles keep 10 screen pixels at any zoom.
function handleOf(placement: Placement, handle: Handle): Record<string, string> {
  return handleStyle(boxOf(placement), handle, view.screen(10), thin.value);
}

// An item turns around its top-left corner, as a top-left aligned OBS item does.
function itemStyle(placement: Placement): Record<string, string> {
  return placement.rotation === 0
    ? boxPx(boxOf(placement))
    : { ...boxPx(boxOf(placement)), transform: `rotate(${placement.rotation}deg)` };
}

// A named box is not a source: it has no picture to scale or cut, so it keeps the box.
function fitOf(item: CanvasItem) {
  return item.look.type === 'poster'
    ? null
    : props.placementOf(item).fit;
}

function layerStyle(item: CanvasItem): Record<string, string> {
  return contentStyle(props.placementOf(item), fitOf(item));
}

// The look sees the size the source runs at: the page of a widget is 1920 x 1080 in a 960 x 540 box at half scale.
function sourcePlacement(item: CanvasItem) {
  const placement = props.placementOf(item);
  const fit = fitOf(item);

  return fit
    ? { ...placement, ...fit.size } as const satisfies Placement
    : placement;
}

// Where the item's content draws, inside its padding.
function contentOf(placement: Placement): Box {
  return insetBox(placement, placement.padding);
}

// The spot of an item OBS draws nothing for keeps 16 screen pixels at any zoom, centered on its position.
function spotOf(placement: Placement) {
  return {
    x: placement.x,
    y: placement.y,
    width: view.screen(16),
    height: view.screen(16),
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
const line = computed<string>(() => view.screenPx(2));
const thin = computed<string>(() => view.screenPx(1));
const labelFont = computed<string>(() => view.screenPx(12));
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
      <!-- list-order: stacking order of the scene, set by OBS; the canvas draws it as it is -->
      <div
        v-for="item in drawn"
        :key="item.id"
        class="absolute origin-top-left"
        :style="itemStyle(placementOf(item))"
        :data-ve-canvas-widget="item.id"
        :data-ve-look="item.look.type"
        :data-ve-selected="isPrimary(item) || undefined"
      >
        <!-- The source draws at its own size, scaled and cut into the box the way OBS does. -->
        <div :style="layerStyle(item)" data-ve-source-layer>
          <CanvasLookView
            :item="item"
            :placement="sourcePlacement(item)"
            :labeled="labeled.has(item.id)"
          />
        </div>
      </div>

      <!-- One press layer over every widget: it picks the smallest box under the pointer, so a small widget on
           top of a big one stays reachable. The layers list is the keyboard route to every widget. -->
      <div
        class="absolute inset-0 cursor-move"
        aria-hidden="true"
        data-ve-press
        @pointerdown="startDrag"
        @pointermove="pointerMove"
        @pointerup="gesture.end"
        @pointercancel="gesture.end"
        @pointerleave="hovered = null"
      />

      <!-- The marks sit in their own layer above every widget and never take a click. -->
      <div class="pointer-events-none absolute inset-0" data-ve-marks>
        <!-- list-order: marks follow the stacking order of the items they sit on -->
        <template v-for="widget in marked" :key="widget.id">
          <!-- An item OBS draws nothing for only marks where it sits: dashed, with no box to resize. -->
          <div
            v-if="!isDrawn(placementOf(widget))"
            class="absolute -translate-1/2 border-dashed border-primary"
            :style="{ ...boxPx(spotOf(placementOf(widget))), borderWidth: line }"
            data-ve-mark
            data-ve-undrawn
          />
          <div
            v-else
            class="absolute border-primary"
            :class="isPrimary(widget) ? 'border-solid' : 'border-dashed'"
            :style="{ ...boxPx(boxOf(placementOf(widget))), borderWidth: line }"
            data-ve-mark
          />
          <template v-if="isPrimary(widget) && isDrawn(placementOf(widget)) && canEdit(widget)">
            <div
              class="absolute border-dashed border-muted-foreground"
              :style="{ ...boxPx(contentOf(placementOf(widget))), borderWidth: thin }"
              data-ve-content-box
            />
            <!-- The resize handles take the press; the rest of this layer lets it through to the press layer. -->
            <!-- list-order: the eight handles are fixed points around the box, not a list to find a row in -->
            <div
              v-for="handle in HANDLES"
              :key="handle"
              class="pointer-events-auto absolute rounded-xs border-primary bg-background"
              :style="handleOf(placementOf(widget), handle)"
              :data-ve-handle="handle"
              @pointerdown="startResize($event, widget, handle)"
              @pointermove="gesture.move"
              @pointerup="gesture.end"
              @pointercancel="gesture.end"
            />
          </template>
        </template>
        <!-- list-order: snap guides are lines drawn where they fall, in the order the snap found them -->
        <template v-for="(guide, index) in guides" :key="index">
          <div class="absolute bg-primary" :style="guideStyle(guide, thin)" data-ve-guide />
          <span
            v-if="guide.gap !== null"
            class="absolute -translate-1/2 rounded-sm bg-primary px-1 text-primary-foreground tabular-nums"
            :style="gapStyle(guide, labelFont)"
            data-ve-gap
          >{{ $t('dashboard.visualEditor.gap', { gap: guide.gap }) }}</span>
        </template>
      </div>
    </div>
  </div>
</template>
