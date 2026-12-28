<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One row of the layers list. A hidden layer reads muted with an eye-off mark; a group row opens on its items.
import { computed, type Component } from 'vue';
import ChevronDown from '~icons/nnz/chevron-down';
import ClosedEye from '~icons/nnz/closed-eye';
import Eye from '~icons/nnz/eye';
import Folder from '~icons/nnz/folder';
import Layers from '~icons/nnz/layers';
import Locked from '~icons/nnz/locked';
import Monitor from '~icons/nnz/monitor';

import type { Widget } from '@/api/widgets';
import IconAction from '@/components/layout/IconAction.vue';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';

import { layerRow, ROW_CLASS, widgetIcon, type LayerRowData } from './layerRows';
import { useEditorAccess } from './useEditorAccess';
import type { ObsLayerKind, Placement, Selection } from './useSceneLayers';

const props = defineProps<{
  row: LayerRowData;
  widgetById: ReadonlyMap<string, Widget>;
  selected: Selection | null;
  picked: readonly string[];
  placementOf: (widget: Widget) => Placement;
}>();

const emit = defineEmits<{
  select: [selection: Selection];
  pick: [id: string];
  toggle: [widget: Widget];
}>();

// Showing or hiding a widget is a write: the eye is only there for a person who may write widgets.
const { canEditWidgets } = useEditorAccess();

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

function isSelected(type: Selection['type'], id: string): boolean {
  return props.selected?.type === type && props.selected.id === id;
}

const children = computed<LayerRowData[]>(() =>
  props.row.type === 'obs'
    ? props.row.layer.children.map((child) => layerRow(child, props.widgetById))
    : [],
);

const rowClass = ROW_CLASS;
// A hidden layer stays readable, only quieter; the eye-off mark says why.
const hiddenClass = 'opacity-60';
</script>

<template>
  <div v-if="row.type === 'widget'" class="flex items-center gap-1">
    <button
      type="button"
      :class="[rowClass, !placementOf(row.widget).visible && hiddenClass]"
      :aria-current="isSelected('widget', row.widget.id) || picked.includes(row.widget.id)"
      data-ve-layer-widget
      @click="clickWidget($event, row.widget)"
    >
      <component :is="widgetIcon(row.widget)" class="size-4 shrink-0" aria-hidden="true" />
      <span class="truncate">{{ row.widget.name }}</span>
    </button>
    <IconAction
      v-if="canEditWidgets"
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
  <Collapsible v-else-if="row.layer.kind === 'group'" default-open class="flex flex-col gap-0.5" data-ve-group>
    <div class="flex items-center gap-1">
      <CollapsibleTrigger
        class="group flex size-9 shrink-0 items-center justify-center rounded-md text-muted-foreground -outline-offset-2! hover:bg-muted hover:text-foreground"
        :aria-label="$t('dashboard.visualEditor.layers.openGroup', { name: row.layer.name })"
        data-ve-group-toggle
      >
        <ChevronDown
          class="size-4 -rotate-90 transition-transform group-data-[state=open]:rotate-0"
          aria-hidden="true"
        />
      </CollapsibleTrigger>
      <button
        type="button"
        :class="[rowClass, !row.layer.shown && hiddenClass]"
        :aria-current="isSelected('obs', row.layer.id)"
        data-ve-layer-obs="group"
        @click="emit('select', { type: 'obs', id: row.layer.id })"
      >
        <Folder class="size-4 shrink-0" aria-hidden="true" />
        <span class="min-w-0 flex-1 truncate">{{ row.layer.name }}</span>
        <span class="shrink-0 text-xs tabular-nums">{{ row.layer.children.length }}</span>
        <ClosedEye
          v-if="!row.layer.shown"
          class="size-4 shrink-0"
          role="img"
          :aria-label="$t('dashboard.visualEditor.layers.hidden')"
        />
      </button>
    </div>
    <CollapsibleContent>
      <ul class="flex flex-col gap-0.5 pl-4" data-ve-group-items>
        <li v-for="child in children" :key="child.key">
          <LayerRow
            :row="child"
            :widget-by-id="widgetById"
            :selected="selected"
            :picked="picked"
            :placement-of="placementOf"
            @select="emit('select', $event)"
            @pick="emit('pick', $event)"
            @toggle="emit('toggle', $event)"
          />
        </li>
      </ul>
    </CollapsibleContent>
  </Collapsible>
  <button
    v-else
    type="button"
    :class="[rowClass, !row.layer.shown && hiddenClass]"
    class="w-full"
    :aria-current="isSelected('obs', row.layer.id)"
    :data-ve-layer-obs="row.layer.kind"
    @click="emit('select', { type: 'obs', id: row.layer.id })"
  >
    <component :is="OBS_ICONS[row.layer.kind]" class="size-4 shrink-0" aria-hidden="true" />
    <span class="min-w-0 flex-1 truncate">{{ row.layer.name }}</span>
    <Locked
      v-if="row.layer.locked"
      class="size-4 shrink-0"
      role="img"
      :aria-label="$t('dashboard.visualEditor.layers.locked')"
    />
    <ClosedEye
      v-if="!row.layer.shown"
      class="size-4 shrink-0"
      role="img"
      :aria-label="$t('dashboard.visualEditor.layers.hidden')"
      data-ve-hidden
    />
  </button>
</template>
