<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One OBS setup in the editor. The page keys this component on the setup, so a switch starts it fresh.
import { useEventListener } from '@vueuse/core';
import { computed, defineAsyncComponent, provide, ref, shallowRef, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';

import { useObsConnectionStatus, useObsInputs, useObsSceneLayout, useObsScenes } from '@/api/obs';
import { useObsSceneItems } from '@/api/obsSources';
import { useWidgets, type Widget } from '@/api/widgets';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { editorHostKey, type CloseGuard } from '@/components/code-editor/editorHost';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { merge } from '@/lib/array';

import InspectorPanel from './InspectorPanel.vue';
import LayersPanel from './LayersPanel.vue';
import { fixtureFromLayout } from './layoutFixture';
import { canvasOf, fixtureLayers, mainScenes, type ObsFixture } from './obsFixture';
import { obsReadState, readsSaved, type ObsReadState } from './obsReadState';
import { providePaintAreas } from './paintAreas';
import { providePreviewFires } from './previewFires';
import { provideSampleLoops } from './sampleLoops';
import SceneCanvas from './SceneCanvas.vue';
import { useEditorAccess } from './useEditorAccess';
import type { Box } from '@/lib/canvas/snap';
import { loadFixture, SETUP_IDS, type SetupId } from './setups';
import {
  CANVAS,
  canvasItemOf,
  flatLayers,
  useObsLayers,
  useWidgetPlacements,
  widgetItem,
  widgetMatcher,
  widgetOwners,
  type CanvasItem,
  type CanvasSize,
  type ObsLayer,
  type Placement,
  type Selection,
  type WidgetMove,
} from './useSceneLayers';

const props = defineProps<{ setup: SetupId }>();

const emit = defineEmits<{ 'update:setup': [setup: SetupId] }>();

const { t } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const { canEditLayer, canEditWidgets } = useEditorAccess();

// A canvas item is dragged or resized only by a person who may write its kind of layer.
function canEditItem(item: CanvasItem): boolean {
  return canEditLayer(item.selection.type);
}

const base: string = 'dashboard.visualEditor';

// The code editor (Monaco and its language tools) loads when Code mode first opens, never with the designer.
// Hovering or focusing the mode switch starts the same import, so the chunk is there by the click.
function loadCodeSession(): Promise<typeof import('./WidgetCodeSession.vue')> {
  return import('./WidgetCodeSession.vue');
}

const WidgetCodeSession = defineAsyncComponent(loadCodeSession);

function warmCodeSession(): void {
  void loadCodeSession();
}

// The canvas frames register here; the inspector's Test buttons fire into them and its loop switch drives them.
providePreviewFires();
providePaintAreas();
provideSampleLoops();

// The view is its own page, so the back button leaves it as any page; Close goes to the overlays page.
function close(): void {
  void router.push({ name: 'dashboard-overlays' });
}

const live = props.setup === 'live';

const setupChoices = computed<Choice[]>(() =>
  SETUP_IDS.map((id) => ({ value: id, label: t(`${base}.setups.${id}`) })),
);
const setupPick = computed<string>({
  get: () => props.setup,
  set: (value: string) => emit('update:setup', value as SetupId),
});

// The saved scene collection: the whole setup for a mock; for the live setup, the fallback and the filters and
// widget ids OBS does not answer.
const savedFixture = shallowRef<ObsFixture | null>(null);

void loadFixture(props.setup).then((loaded) => {
  savedFixture.value = loaded;
});

// A mocked setup shows none of this channel's widgets: its browser sources are the other streamer's own.
const widgets = useWidgets(channelId);
const widgetList = computed<Widget[]>(() =>
  live
    ? widgets.data.value ?? []
    : [],
);

const status = useObsConnectionStatus(channelId);
const obsOn = computed<boolean>(() => live && status.data.value?.isEnabled === true);
const scenes = useObsScenes(channelId, obsOn);
const inputs = useObsInputs(channelId, obsOn);
const layout = useObsSceneLayout(channelId, obsOn);

// OBS's own layout, when the bot answers it, is the collection the canvas draws: every scene, box and group as
// OBS has them now.
const liveFixture = computed<ObsFixture | null>(() =>
  layout.data.value && layout.data.value.scenes.length > 0
    ? fixtureFromLayout(layout.data.value, savedFixture.value)
    : null,
);
const fixture = computed<ObsFixture | null>(() => liveFixture.value ?? savedFixture.value);
const layoutPending = computed<boolean>(() => obsOn.value && layout.isPending.value);

const canvasSize = computed<CanvasSize>(() =>
  fixture.value
    ? canvasOf(fixture.value)
    : CANVAS,
);

// OBS closed or not reachable: the live setup shows the saved scene collection, so the widgets stay on the canvas.
const saved = computed<boolean>(() =>
  readsSaved({
    live,
    fixtureLoaded: fixture.value !== null,
    statusPending: status.isPending.value,
    obsOn: obsOn.value,
    scenesPending: scenes.isPending.value,
    scenesError: scenes.isError.value,
    sceneCount: scenes.data.value?.length ?? 0,
  }),
);
// A bot without the layout read still asks OBS scene by scene, with the saved boxes.
const readsObs = computed<boolean>(() =>
  live && !saved.value && !layoutPending.value && liveFixture.value === null);

type SceneEntry = { name: string; current: boolean };

function fixtureScenes(loaded: ObsFixture): SceneEntry[] {
  return mainScenes(loaded).map((scene) => ({
    name: scene.name,
    current: scene.name === loaded.currentScene,
  }));
}

const sceneList = computed<SceneEntry[]>(() => {
  if (readsObs.value)
    return (scenes.data.value ?? []).map((scene) => ({
      name: scene.name,
      current: scene.isCurrent,
    }));

  return fixture.value
    ? fixtureScenes(fixture.value)
    : [];
});

// The scene on air opens first; switching here never switches OBS.
const sceneName = ref<string | null>(null);

watch(
  sceneList,
  (list: SceneEntry[]) => {
    if (sceneName.value !== null || list.length === 0) return;

    sceneName.value = (list.find((scene) => scene.current) ?? list[0])?.name ?? null;
  },
  { immediate: true },
);

const sceneChoices = computed<Choice[]>(() =>
  sceneList.value.map((scene) => ({ value: scene.name, label: scene.name })),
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

const liveSceneName = computed<string | null>(() =>
  readsObs.value
    ? sceneName.value
    : null,
);
const items = useObsSceneItems(channelId, liveSceneName);

const collectionLayers = computed<ObsLayer[]>(() =>
  fixture.value && sceneName.value !== null
    ? fixtureLayers(fixture.value, sceneName.value, widgetMatcher(widgetList.value))
    : [],
);
const liveLayers = useObsLayers(items.data, scenes.data, inputs.data, widgetList, collectionLayers);
const obsLayers = computed<ObsLayer[]>(() =>
  readsObs.value
    ? liveLayers.value
    : collectionLayers.value,
);
const allLayers = computed<ObsLayer[]>(() => flatLayers(obsLayers.value));
const widgetLayers = computed<Map<string, string>>(() => widgetOwners(allLayers.value));

const widgetById = computed<Map<string, Widget>>(() =>
  new Map<string, Widget>(widgetList.value.map((widget) => [widget.id, widget] as const)),
);

function widgetsOf(ids: readonly string[]): Widget[] {
  return ids.flatMap((id) => widgetById.value.get(id) ?? []);
}

// The scene's own widgets, top first as OBS lists them.
const sceneWidgetIds = computed<string[]>(() =>
  allLayers.value.flatMap((layer) => layer.widgetId ?? []),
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
// video and any other source shows as a named box; a group places its own items instead of itself.
function layerItem(layer: ObsLayer, index: number): CanvasItem | null {
  return canvasItemOf(layer, index, {
    widgets: widgetById.value,
    owners: widgetLayers.value,
    canvas: canvasSize.value,
  });
}

const sceneItems = computed<readonly CanvasItem[]>(() => {
  const own = allLayers.value.flatMap((layer, index) => layerItem(layer, index) ?? []);

  return merge(addedWidgets.value.map((widget) => widgetItem(widget)), own);
});

// The canvas paints bottom first, so the top layer is drawn last.
const canvasItems = computed<CanvasItem[]>(() => [...sceneItems.value].reverse());

const itemByKey = computed<Map<string, CanvasItem>>(() =>
  new Map<string, CanvasItem>(sceneItems.value.map((item) => [item.id, item] as const)),
);

function addWidget(widget: Widget): void {
  addedIds.value = [widget.id, ...addedIds.value];
  select({ type: 'widget', id: widget.id });
}

const obsState = computed<ObsReadState>(() =>
  layoutPending.value
    ? 'loading'
    : obsReadState({
        live: readsObs.value,
        fixtureLoaded: fixture.value !== null,
        statusPending: status.isPending.value,
        obsOn: obsOn.value,
        scenesPending: scenes.isPending.value,
        scenesError: scenes.isError.value,
        sceneName: liveSceneName.value,
        itemsPending: items.isPending.value,
        itemsError: items.isError.value,
      }),
);

const placements = useWidgetPlacements();
const selected = ref<Selection | null>(null);

const selectedWidget = computed<Widget | null>(() =>
  selected.value?.type === 'widget'
    ? widgetList.value.find((widget) => widget.id === selected.value?.id) ?? null
    : null,
);
const selectedObs = computed<ObsLayer | null>(() =>
  selected.value?.type === 'obs'
    ? allLayers.value.find((layer) => layer.id === selected.value?.id) ?? null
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
  return placements.placementOf(itemByKey.value.get(widget.id) ?? widgetItem(widget));
}

function applyMoves(moves: WidgetMove[]): void {
  for (const move of moves) {
    placements.change(move.id, { x: move.x, y: move.y });
  }
}

function applyResize(id: string, box: Box): void {
  placements.change(id, box);
}

// Ctrl+Z undoes a drag, a resize or an inspector change, Ctrl+Shift+Z (or Ctrl+Y) redoes it. A text field keeps
// its own undo.
const TEXT_FIELD = 'input, textarea, [contenteditable="true"]';

function undoKey(event: KeyboardEvent): void {
  const inField = event.target instanceof Element && event.target.closest(TEXT_FIELD) !== null;

  if (!(event.ctrlKey || event.metaKey) || inField || mode.value === 'code') return;

  const key = event.key.toLowerCase();
  const redo = key === 'y' || (key === 'z' && event.shiftKey);

  if (key !== 'z' && !redo) return;

  event.preventDefault();

  if (redo) {
    placements.redo();
  } else {
    placements.undo();
  }
}

useEventListener(document, 'keydown', undoKey);

function toggle(widget: Widget): void {
  placements.change(widget.id, { visible: !widgetPlacement(widget).visible });
}

function changeSelected(patch: Partial<Placement>): void {
  if (selectedItem.value) {
    placements.change(selectedItem.value.id, patch);
    placements.commit();
  }
}

function resetSelected(): void {
  if (selectedItem.value) {
    placements.reset(selectedItem.value);
    placements.commit();
  }
}

type ViewMode = 'designer' | 'code';

const mode = ref<ViewMode>('designer');
const modeOptions = computed(() => [
  { value: 'designer' as const, label: t(`${base}.mode.designer`) },
  { value: 'code' as const, label: t(`${base}.mode.code`) },
]);

// Code mode is this page: the code editor puts its compile result and Save & Compile in the bar, and Close and the
// mode switch ask it first, so unsaved code is never lost.
const codeControls = useTemplateRef<HTMLElement>('codeControls');
const codeGuard = shallowRef<CloseGuard | null>(null);

provide(editorHostKey, { controls: codeControls, guard: codeGuard });

function leaveCode(proceed: () => void): void {
  if (mode.value === 'code' && codeGuard.value) {
    codeGuard.value(proceed);

    return;
  }

  proceed();
}

const modePick = computed<ViewMode>({
  get: () => mode.value,
  set: (next: ViewMode) =>
    leaveCode(() => {
      mode.value = next;
    }),
});

function exit(): void {
  leaveCode(close);
}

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
      v-if="mode === 'designer'"
      :obs-layers="obsLayers"
      :added="addedWidgets"
      :others="otherWidgets"
      :widget-by-id="widgetById"
      :obs-state="obsState"
      :saved="saved"
      :live="live"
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
        <span class="text-sm text-muted-foreground">{{ $t(`${base}.setup`) }}</span>
        <OptionSelect
          v-model="setupPick"
          class="h-8 w-40"
          :options="setupChoices"
          :aria-label="$t(`${base}.setup`)"
          data-ve-setup
        />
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
          v-if="canEditWidgets"
          v-model="modePick"
          :label="$t(`${base}.mode.label`)"
          :options="modeOptions"
          data-ve-mode
          @pointerenter="warmCodeSession"
          @focusin="warmCodeSession"
        />
        <Button variant="outline" data-ve-close @click="exit">
          {{ $t(`${base}.close`) }}
        </Button>
        <!-- The code editor's compile result and Save & Compile land here, after Close: the one primary action. -->
        <div
          v-if="mode === 'code'"
          ref="codeControls"
          class="flex items-center gap-3"
          data-ve-code-controls
        />
      </header>

      <section
        v-if="mode === 'designer'"
        class="flex min-h-0 flex-1 flex-col rounded-xl border bg-card p-2"
        :aria-label="$t(`${base}.mode.designer`)"
      >
        <SceneCanvas
          ref="canvas"
          :canvas="canvasSize"
          :items="canvasItems"
          :selected="selectedKey"
          :picked="picked"
          :placement-of="placements.placementOf"
          :group-of="placements.groupOf"
          :can-edit="canEditItem"
          @select="selectKey"
          @pick="pick"
          @move="applyMoves"
          @resize="applyResize"
          @commit="placements.commit"
        />
      </section>

      <!-- Code mode: the editor is the page itself, with its own tool windows and the live preview beside the code. -->
      <section
        v-else
        class="min-h-0 flex-1 overflow-hidden rounded-xl border"
        :aria-label="$t(`${base}.mode.code`)"
      >
        <WidgetCodeSession
          v-if="selectedWidget"
          :key="selectedWidget.id"
          :widget="selectedWidget"
          @close="mode = 'designer'"
        />
        <EmptyState v-else :description="$t(`${base}.code.pick`)" data-ve-code-state />
      </section>

      <footer
        class="flex h-8 shrink-0 items-center gap-3 rounded-full border bg-card px-3 text-xs text-muted-foreground"
        data-ve-status
      >
        <span data-ve-prototype>{{ $t(`${base}.prototype`) }}</span>
        <span data-ve-credits>{{ $t(`${base}.sampleCredits`) }}</span>
        <span class="flex-1" />
        <span>{{ $t(`${base}.hint`) }}</span>
        <span>{{ $t(`${base}.canvasSize`, canvasSize) }}</span>
        <span v-if="mode === 'designer'">{{ $t(`${base}.zoom`, { zoom }) }}</span>
      </footer>
    </div>

    <InspectorPanel
      v-if="mode === 'designer'"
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
