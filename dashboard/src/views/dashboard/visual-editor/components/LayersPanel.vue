<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, type Component } from 'vue';
import Plus from '~icons/nnz/add';
import ChevronDown from '~icons/nnz/chevron-down';
import ClosedEye from '~icons/nnz/closed-eye';
import Eye from '~icons/nnz/eye';
import Folder from '~icons/nnz/folder';
import Layers from '~icons/nnz/layers';
import Locked from '~icons/nnz/locked';
import Monitor from '~icons/nnz/monitor';
import PictureInPicture from '~icons/nnz/picture-in-picture';

import type { Widget } from '@/api/widgets';
import EmptyState from '@/components/layout/EmptyState.vue';
import IconAction from '@/components/layout/IconAction.vue';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { merge } from '@/lib/array';
import { overlayKind } from '@/views/dashboard/overlays/components/overlayKind';

import type { ObsLayer, ObsLayerKind, Placement, Selection } from './useSceneLayers';

const props = defineProps<{
  // The scene's layers in OBS order, top first; a widget's source shows as that widget.
  obsLayers: readonly ObsLayer[];
  // Widgets put on the canvas here; they sit above the scene's own layers.
  added: readonly Widget[];
  // The channel's widgets that are not in the scene.
  others: readonly Widget[];
  widgetById: ReadonlyMap<string, Widget>;
  obsState: 'loading' | 'error' | 'off' | 'ready';
  selected: Selection | null;
  picked: readonly string[];
  placementOf: (widget: Widget) => Placement;
}>();

const emit = defineEmits<{
  select: [selection: Selection];
  pick: [id: string];
  toggle: [widget: Widget];
  add: [widget: Widget];
}>();

type Row =
  | {
    type: 'widget';
    key: string;
    widget: Widget;
  } |
  {
    type: 'obs';
    key: string;
    layer: ObsLayer;
  };

function addedRow(widget: Widget) {
  return {
    type: 'widget',
    key: `added-${widget.id}`,
    widget,
  } as const satisfies Row;
}

function layerRow(layer: ObsLayer) {
  const widget = layer.widgetId === null
    ? undefined
    : props.widgetById.get(layer.widgetId);

  return widget
    ? {
      type: 'widget',
      key: layer.id,
      widget,
    } as const satisfies Row
    : {
      type: 'obs',
      key: layer.id,
      layer,
    } as const satisfies Row;
}

const rows = computed<readonly Row[]>(() =>
  merge(props.added.map(addedRow), props.obsLayers.map(layerRow)),
);

// Shift-click picks more widgets, as on the canvas.
function clickWidget(event: MouseEvent, widget: Widget): void {
  if (event.shiftKey) {
    emit('pick', widget.id);
  } else {
    emit('select', { type: 'widget', id: widget.id });
  }
}

const OBS_ICONS = {
  source: Monitor,
  scene: Layers,
  group: Folder,
} as const satisfies Record<ObsLayerKind, Component>;

function widgetIcon(widget: Widget): Component {
  return overlayKind(widget.eventSubscriptions).icon ?? PictureInPicture;
}

function isSelected(type: Selection['type'], id: string): boolean {
  return props.selected?.type === type && props.selected.id === id;
}

const rowClass =
  'flex min-h-9 min-w-0 flex-1 items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm text-muted-foreground ' +
  'transition-colors outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring ' +
  'aria-[current=true]:bg-muted aria-[current=true]:text-foreground';
</script>

<template>
  <section
    class="flex min-h-0 w-64 shrink-0 flex-col gap-1 overflow-hidden rounded-xl border bg-card p-2"
    :aria-label="$t('dashboard.visualEditor.layers.title')"
    data-ve-layers
  >
    <header class="flex h-9 shrink-0 items-center pl-2">
      <h2 class="truncate text-xs font-medium text-muted-foreground">
        {{ $t('dashboard.visualEditor.layers.title') }}
      </h2>
    </header>
    <div class="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto">
      <p v-if="obsState !== 'ready'" class="px-2 text-sm text-muted-foreground" data-ve-obs-state>
        {{ $t(`dashboard.visualEditor.layers.obsState.${obsState}`) }}
      </p>
      <ul v-else class="flex flex-col gap-0.5" data-ve-scene-tree>
        <li v-for="row in rows" :key="row.key" class="flex flex-col">
          <div v-if="row.type === 'widget'" class="flex items-center gap-1">
            <button
              type="button"
              :class="rowClass"
              :aria-current="isSelected('widget', row.widget.id) || picked.includes(row.widget.id)"
              data-ve-layer-widget
              @click="clickWidget($event, row.widget)"
            >
              <component :is="widgetIcon(row.widget)" class="size-4 shrink-0" aria-hidden="true" />
              <span class="truncate" :class="!placementOf(row.widget).visible && 'line-through'">
                {{ row.widget.name }}
              </span>
            </button>
            <IconAction
              :label="$t(placementOf(row.widget).visible
                ? 'dashboard.visualEditor.layers.hide'
                : 'dashboard.visualEditor.layers.show', { name: row.widget.name })"
              data-ve-layer-toggle
              @click="emit('toggle', row.widget)"
            >
              <Eye v-if="placementOf(row.widget).visible" class="size-4" aria-hidden="true" />
              <ClosedEye v-else class="size-4" aria-hidden="true" />
            </IconAction>
          </div>
          <template v-else>
            <button
              type="button"
              :class="rowClass"
              class="w-full"
              :aria-current="isSelected('obs', row.layer.id)"
              :data-ve-layer-obs="row.layer.kind"
              @click="emit('select', { type: 'obs', id: row.layer.id })"
            >
              <component :is="OBS_ICONS[row.layer.kind]" class="size-4 shrink-0" aria-hidden="true" />
              <span class="min-w-0 flex-1 truncate" :class="!row.layer.shown && 'line-through'">
                {{ row.layer.name }}
              </span>
              <Locked
                v-if="row.layer.kind === 'group' || row.layer.locked"
                class="size-4 shrink-0"
                :aria-label="$t('dashboard.visualEditor.layers.locked')"
              />
            </button>
            <p
              v-if="row.layer.kind === 'group'"
              class="pr-2 pb-1 pl-8 text-xs text-muted-foreground"
              data-ve-group-note
            >
              {{ $t('dashboard.visualEditor.layers.groupNote') }}
            </p>
          </template>
        </li>
        <li v-if="rows.length === 0" class="px-2 text-sm text-muted-foreground">
          {{ $t('dashboard.visualEditor.layers.emptyScene') }}
        </li>
      </ul>

      <Collapsible v-if="others.length > 0" class="flex flex-col gap-0.5" data-ve-add-section>
        <CollapsibleTrigger
          class="group flex h-9 items-center gap-2 rounded-md px-2 text-left text-xs font-medium text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          data-ve-add-toggle
        >
          <ChevronDown
            class="size-4 shrink-0 transition-transform group-data-[state=open]:rotate-180 motion-reduce:transition-none"
            aria-hidden="true"
          />
          {{ $t('dashboard.visualEditor.layers.addToScene', { count: others.length }) }}
        </CollapsibleTrigger>
        <CollapsibleContent>
          <ul class="flex flex-col gap-0.5">
            <li v-for="widget in others" :key="widget.id">
              <button
                type="button"
                :class="rowClass"
                class="w-full"
                :aria-label="$t('dashboard.visualEditor.layers.add', { name: widget.name })"
                data-ve-layer-add
                @click="emit('add', widget)"
              >
                <component :is="widgetIcon(widget)" class="size-4 shrink-0" aria-hidden="true" />
                <span class="min-w-0 flex-1 truncate">{{ widget.name }}</span>
                <Plus class="size-4 shrink-0" aria-hidden="true" />
              </button>
            </li>
          </ul>
        </CollapsibleContent>
      </Collapsible>
      <EmptyState
        v-if="widgetById.size === 0"
        bare
        :description="$t('dashboard.visualEditor.layers.noWidgets')"
      />
    </div>
  </section>
</template>
