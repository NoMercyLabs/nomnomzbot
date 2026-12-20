<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';
import Plus from '~icons/nnz/add';
import ChevronDown from '~icons/nnz/chevron-down';

import type { Widget } from '@/api/widgets';
import EmptyState from '@/components/layout/EmptyState.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { useCan } from '@/composables/useCan';
import { merge } from '@/lib/array';
import { sortedByText } from '@/lib/order';

import LayerRow from './LayerRow.vue';
import type { ObsReadState } from './obsReadState';
import { addedRow, layerRow, ROW_CLASS, widgetIcon, type LayerRowData } from './layerRows';
import type { ObsLayer, Placement, Selection } from './useSceneLayers';

const props = defineProps<{
  // The scene's layers in OBS order, top first; a widget's source shows as that widget.
  obsLayers: readonly ObsLayer[];
  // Widgets put on the canvas here; they sit above the scene's own layers.
  added: readonly Widget[];
  // The channel's widgets that are not in the scene.
  others: readonly Widget[];
  widgetById: ReadonlyMap<string, Widget>;
  obsState: ObsReadState;
  selected: Selection | null;
  picked: readonly string[];
  placementOf: (widget: Widget) => Placement;
}>();

const emit = defineEmits<{
  select: [selection: Selection];
  pick: [id: string];
  toggle: [widget: Widget];
  add: [widget: Widget];
  // The one way on from a state with no scene: set OBS up, or ask it again.
  setup: [];
  retry: [];
}>();

// The state's one action: OBS not set up or the bridge down goes to the OBS page, every other asks OBS again.
function runStateAction(): void {
  if (props.obsState === 'notSetUp' || props.obsState === 'bridgeDown')
    return emit('setup');

  emit('retry');
}

const { can } = useCan();

const rows = computed<readonly LayerRowData[]>(() => {
  const sceneRows = props.obsLayers.map((layer) => layerRow(layer, props.widgetById));

  return merge(props.added.map(addedRow), sceneRows);
});

// The widgets to add are a picker of names, so they read A to Z.
const addable = computed<Widget[]>(() => sortedByText(props.others, (widget) => widget.name));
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
      <div
        v-if="obsState !== 'ready'"
        class="flex flex-col items-start gap-2 px-2"
        data-ve-obs-state
      >
        <p class="text-sm text-muted-foreground">
          {{ $t(`dashboard.visualEditor.layers.obsState.${obsState}.text`) }}
        </p>
        <Button
          v-if="obsState !== 'loading' && can('obs:scene:read')"
          size="sm"
          variant="outline"
          data-ve-obs-action
          @click="runStateAction"
        >
          {{ $t(`dashboard.visualEditor.layers.obsState.${obsState}.action`) }}
        </Button>
      </div>
      <ul v-else class="flex flex-col gap-0.5" data-ve-scene-tree>
        <!-- list-order: OBS stacking order, top layer first; the scene sets it, not the name -->
        <li v-for="row in rows" :key="row.key" class="flex flex-col">
          <LayerRow
            :row="row"
            :widget-by-id="widgetById"
            :selected="selected"
            :picked="picked"
            :placement-of="placementOf"
            @select="emit('select', $event)"
            @pick="emit('pick', $event)"
            @toggle="emit('toggle', $event)"
          />
        </li>
        <li v-if="rows.length === 0" class="px-2 text-sm text-muted-foreground">
          {{ $t('dashboard.visualEditor.layers.emptyScene') }}
        </li>
      </ul>

      <Collapsible v-if="others.length > 0 && can('widget:write')" class="flex flex-col gap-0.5" data-ve-add-section>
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
            <li v-for="widget in addable" :key="widget.id">
              <button
                type="button"
                :class="ROW_CLASS"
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
