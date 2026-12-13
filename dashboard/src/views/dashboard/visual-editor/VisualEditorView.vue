<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';

import { useObsConnectionStatus, useObsInputs, useObsScenes, type ObsScene } from '@/api/obs';
import { useObsSceneItems } from '@/api/obsSources';
import { useWidgets, type Widget } from '@/api/widgets';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { merge } from '@/lib/array';

import InspectorPanel from './components/InspectorPanel.vue';
import LayersPanel from './components/LayersPanel.vue';
import SceneCanvas from './components/SceneCanvas.vue';
import {
  CANVAS,
  obsItem,
  useObsLayers,
  useWidgetPlacements,
  widgetItem,
  type CanvasItem,
  type ObsLayer,
  type Placement,
  type Selection,
  type WidgetMove,
} from './components/useSceneLayers';
import WidgetSourceView from './components/WidgetSourceView.vue';

const { t } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const base: string = 'dashboard.visualEditor';

// The view is its own page, so the back button leaves it as any page; Close goes to the overlays page.
function close(): void {
  void router.push({ name: 'dashboard-overlays' });
}

const widgets = useWidgets(channelId);
const widgetList = computed<Widget[]>(() => widgets.data.value ?? []);

const status = useObsConnectionStatus(channelId);
const obsOn = computed<boolean>(() => status.data.value?.isEnabled === true);
const scenes = useObsScenes(channelId, obsOn);
const inputs = useObsInputs(channelId, obsOn);

// The scene on air opens first; switching here never switches OBS.
const sceneName = ref<string | null>(null);

watch(
  () => scenes.data.value,
  (list: ObsScene[] | undefined) => {
    if (sceneName.value !== null || !list || list.length === 0) return;

    sceneName.value = (list.find((scene) => scene.isCurrent) ?? list[0])?.name ?? null;
  },
  { immediate: true },
);

const sceneChoices = computed<Choice[]>(() =>
  (scenes.data.value ?? []).map((scene) => ({ value: scene.name, label: scene.name })),
);
const scenePick = computed<string>({
  get: () => sceneName.value ?? '',
  set: (value: string) => {
    sceneName.value = value;

    if (selected.value?.type === 'obs') {
      selected.value = null;
    }
  },
});

const items = useObsSceneItems(channelId, sceneName);
const obsLayers = useObsLayers(items.data, scenes.data, inputs.data, widgetList);

const widgetById = computed<Map<string, Widget>>(() =>
  new Map<string, Widget>(widgetList.value.map((widget) => [widget.id, widget] as const)),
);

function widgetsOf(ids: readonly string[]): Widget[] {
  return ids.flatMap((id) => widgetById.value.get(id) ?? []);
}

// The scene's own widgets, top first as OBS lists them.
const sceneWidgetIds = computed<string[]>(() =>
  obsLayers.value.flatMap((layer) => layer.widgetId ?? []),
);

// Widgets put on the canvas here, newest on top; they stay in this page only.
const addedIds = ref<string[]>([]);

watch(sceneName, () => {
  addedIds.value = [];
});

const addedWidgets = computed<Widget[]>(() => widgetsOf(addedIds.value));
const otherWidgets = computed<Widget[]>(() => {
  const inScene = new Set<string>(merge(sceneWidgetIds.value, addedIds.value));

  return widgetList.value.filter((widget) => !inScene.has(widget.id));
});

// Every placement in OBS order, top first: added widgets, then the scene's own layers. A capture plays a test
// video and any other source shows as a named box; a group stays out.
function layerItems(layer: ObsLayer, index: number): CanvasItem[] {
  const widget = layer.widgetId === null
    ? undefined
    : widgetById.value.get(layer.widgetId);

  const item = widget
    ? widgetItem(widget)
    : obsItem(layer, index);

  return item === null
    ? []
    : [item];
}

const sceneItems = computed<readonly CanvasItem[]>(() =>
  merge(addedWidgets.value.map(widgetItem), obsLayers.value.flatMap(layerItems)),
);

// The canvas paints bottom first, so the top layer is drawn last.
const canvasItems = computed<CanvasItem[]>(() => [...sceneItems.value].reverse());

const itemByKey = computed<Map<string, CanvasItem>>(() =>
  new Map<string, CanvasItem>(sceneItems.value.map((item) => [item.id, item] as const)),
);

function addWidget(widget: Widget): void {
  addedIds.value = [widget.id, ...addedIds.value];
  select({ type: 'widget', id: widget.id });
}

const obsState = computed<'loading' | 'error' | 'off' | 'ready'>(() => {
  if (status.isPending.value)
    return 'loading';

  if (!obsOn.value)
    return 'off';

  if (scenes.isError.value || items.isError.value)
    return 'error';

  return items.isPending.value
    ? 'loading'
    : 'ready';
});

const placements = useWidgetPlacements();
const selected = ref<Selection | null>(null);

const selectedWidget = computed<Widget | null>(() =>
  selected.value?.type === 'widget'
    ? widgetList.value.find((widget) => widget.id === selected.value?.id) ?? null
    : null,
);
const selectedObs = computed<ObsLayer | null>(() =>
  selected.value?.type === 'obs'
    ? obsLayers.value.find((layer) => layer.id === selected.value?.id) ?? null
    : null,
);

// The canvas names an item by its placement key: a widget id, or `obs:` and the scene item id.
function keyOf(selection: Selection | null): string | null {
  if (selection === null)
    return null;

  return selection.type === 'widget'
    ? selection.id
    : `obs:${selection.id}`;
}

const selectedKey = computed<string | null>(() => keyOf(selected.value));
const selectedItem = computed<CanvasItem | null>(() =>
  selectedKey.value === null
    ? null
    : itemByKey.value.get(selectedKey.value) ?? null,
);
const selectedPlacement = computed<Placement | null>(() =>
  selectedItem.value
    ? placements.placementOf(selectedItem.value)
    : null,
);

// Shift-picked items (placement keys), to link them as one unit; a plain click starts a new pick.
const picked = ref<string[]>([]);

function select(next: Selection): void {
  selected.value = next;
  picked.value = [];
}

function selectKey(key: string): void {
  const item = itemByKey.value.get(key);

  if (item) {
    select(item.selection);
  }
}

function pick(key: string): void {
  const item = itemByKey.value.get(key);

  if (!item) return;

  const start: string[] = picked.value.length === 0 && selectedKey.value !== null
    ? [selectedKey.value]
    : picked.value;

  picked.value = start.includes(key)
    ? start.filter((other) => other !== key)
    : [...start, key];

  selected.value = item.selection;
}

function linkPicked(): void {
  placements.link(picked.value);
  picked.value = [];
}

function unlinkSelected(): void {
  if (selectedItem.value) {
    placements.unlink(selectedItem.value.id);
  }
}

const linkedCount = computed<number>(() =>
  selectedItem.value
    ? placements.groupOf(selectedItem.value.id).length
    : 0,
);

function widgetPlacement(widget: Widget): Placement {
  return placements.placementOf(widgetItem(widget));
}

function applyMoves(moves: WidgetMove[]): void {
  for (const move of moves) {
    placements.change(move.id, { x: move.x, y: move.y });
  }
}

function toggle(widget: Widget): void {
  placements.change(widget.id, { visible: !widgetPlacement(widget).visible });
}

function changeSelected(patch: Partial<Placement>): void {
  if (selectedItem.value) {
    placements.change(selectedItem.value.id, patch);
  }
}

function resetSelected(): void {
  if (selectedItem.value) {
    placements.reset(selectedItem.value);
  }
}

type ViewMode = 'designer' | 'code';

const mode = ref<ViewMode>('designer');
const modeOptions = computed(() => [
  { value: 'designer' as const, label: t(`${base}.mode.designer`) },
  { value: 'code' as const, label: t(`${base}.mode.code`) },
]);

const canvas = useTemplateRef<InstanceType<typeof SceneCanvas>>('canvas');
const zoom = computed<number>(() => Math.round((canvas.value?.scale ?? 0) * 100));
</script>

<template>
  <!-- Its own full-screen view, like the code editor window: no dashboard sidebar or header (Stoney 2026-12-13). -->
  <div
    data-own-keys
    class="fixed inset-0 z-50 flex gap-2 bg-background p-2 text-foreground"
    role="dialog"
    aria-modal="true"
    :aria-label="$t(`${base}.title`)"
    data-visual-editor
  >
    <LayersPanel
      :obs-layers="obsLayers"
      :added="addedWidgets"
      :others="otherWidgets"
      :widget-by-id="widgetById"
      :obs-state="obsState"
      :selected="selected"
      :picked="picked"
      :placement-of="widgetPlacement"
      @select="select"
      @pick="pick"
      @toggle="toggle"
      @add="addWidget"
    />

    <div class="flex min-w-0 flex-1 flex-col gap-2">
      <!-- The editor's top bar is a pill, like the code editor's bars. -->
      <header class="flex shrink-0 items-center gap-3 rounded-full border bg-card py-1.5 pr-1.5 pl-4" data-ve-topbar>
        <h2 class="truncate text-sm font-semibold">{{ $t(`${base}.title`) }}</h2>
        <span class="text-sm text-muted-foreground">{{ $t(`${base}.scene`) }}</span>
        <OptionSelect
          v-model="scenePick"
          class="h-8 w-56"
          :options="sceneChoices"
          :placeholder="$t(`${base}.noScene`)"
          :disabled="sceneChoices.length === 0"
          :aria-label="$t(`${base}.scene`)"
          data-ve-scene
        />
        <span class="flex-1" />
        <SegmentedControl
          v-model="mode"
          :label="$t(`${base}.mode.label`)"
          :options="modeOptions"
          data-ve-mode
        />
        <Button variant="outline" data-ve-close @click="close">
          {{ $t(`${base}.close`) }}
        </Button>
      </header>

      <section
        class="flex min-h-0 flex-1 flex-col rounded-xl border bg-card p-2"
        :aria-label="$t(mode === 'designer' ? `${base}.mode.designer` : `${base}.mode.code`)"
      >
        <SceneCanvas
          v-show="mode === 'designer'"
          ref="canvas"
          :items="canvasItems"
          :selected="selectedKey"
          :picked="picked"
          :placement-of="placements.placementOf"
          :group-of="placements.groupOf"
          @select="selectKey"
          @pick="pick"
          @move="applyMoves"
        />
        <WidgetSourceView v-if="mode === 'code'" :widget="selectedWidget" />
      </section>

      <footer
        class="flex h-8 shrink-0 items-center gap-3 rounded-full border bg-card px-3 text-xs text-muted-foreground"
        data-ve-status
      >
        <span data-ve-prototype>{{ $t(`${base}.prototype`) }}</span>
        <span class="flex-1" />
        <span>{{ $t(`${base}.hint`) }}</span>
        <span>{{ $t(`${base}.canvasSize`, { width: CANVAS.width, height: CANVAS.height }) }}</span>
        <span v-if="mode === 'designer'">{{ $t(`${base}.zoom`, { zoom }) }}</span>
      </footer>
    </div>

    <InspectorPanel
      :widget="selectedWidget"
      :obs-layer="selectedObs"
      :placement="selectedPlacement"
      :changed="selectedItem !== null && placements.changed(selectedItem.id)"
      :capture="selectedItem?.look.type === 'video'"
      :picked-count="picked.length"
      :linked-count="linkedCount"
      @change="changeSelected"
      @reset="resetSelected"
      @link="linkPicked"
      @unlink="unlinkSelected"
    />
  </div>
</template>
