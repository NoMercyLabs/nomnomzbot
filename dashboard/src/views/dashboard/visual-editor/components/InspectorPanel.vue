<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import Play from '~icons/nnz/play';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useObsSourceFilters, type ObsFilter } from '@/api/obsSources';
import { useTestWidgetEvent, type Widget, type WidgetTestResult } from '@/api/widgets';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';
import type { JsonValue } from '@/lib/json';
import { plainEvent } from '@/views/dashboard/overlays/components/overlayKind';

import { MASKS, type Mask, type ObsLayer, type Placement } from './useSceneLayers';

const props = defineProps<{
  widget: Widget | null;
  obsLayer: ObsLayer | null;
  placement: Placement | null;
  changed: boolean;
  // The selected item is a capture: it shows on a test video, so its crop, mask and blur can be set.
  capture: boolean;
  // How many widgets are shift-picked, and how many move with the selected one.
  pickedCount: number;
  linkedCount: number;
}>();

const emit = defineEmits<{
  change: [patch: Partial<Placement>];
  reset: [];
  link: [];
  unlink: [];
}>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const base: string = 'dashboard.visualEditor.inspector';

const FIELDS = ['x', 'y', 'width', 'height'] as const;

type Field = (typeof FIELDS)[number];

function setField(field: Field, raw: string | number): void {
  const value = Math.round(Number(raw));

  if (Number.isFinite(value)) {
    emit('change', { [field]: value });
  }
}

const SIDES = ['top', 'right', 'bottom', 'left'] as const;

type Side = (typeof SIDES)[number];

function setPadding(side: Side, raw: string | number): void {
  const rounded = Math.round(Number(raw));
  const value = Math.max(0, rounded);

  if (props.placement && Number.isFinite(value)) {
    emit('change', { padding: { ...props.placement.padding, [side]: value } });
  }
}

// A whole number of pixels, never below zero.
function pixels(raw: string | number): number {
  const rounded = Math.round(Number(raw));

  return Math.max(0, rounded);
}

function setCrop(side: Side, raw: string | number): void {
  const value = pixels(raw);

  if (props.placement && Number.isFinite(value)) {
    emit('change', { crop: { ...props.placement.crop, [side]: value } });
  }
}

function setBlur(raw: string | number): void {
  const value = pixels(raw);

  if (Number.isFinite(value)) {
    emit('change', { blur: value });
  }
}

const mask = computed<Mask>({
  get: () => props.placement?.mask ?? 'none',
  set: (value: Mask) => emit('change', { mask: value }),
});
const maskOptions = computed(() =>
  MASKS.map((value) => ({ value, label: t(`${base}.mask.${value}`) })),
);

const visible = computed<boolean>({
  get: () => props.placement?.visible ?? false,
  set: (value: boolean) => emit('change', { visible: value }),
});

function shortValue(value: JsonValue | undefined): string {
  if (value === null || value === undefined)
    return '-';

  if (typeof value === 'object')
    return JSON.stringify(value);

  return String(value);
}

const settingItems = computed<KeyValueItem[]>(() =>
  Object.entries(props.widget?.settings ?? {}).map(([key, value]) => ({
    label: key,
    // The settings are the widget's saved JSON.
    value: shortValue(value as JsonValue),
  })),
);

// Filters exist on sources and nested scenes; the bot cannot read inside a group yet.
const filterSource = computed<string | null>(() =>
  props.obsLayer && props.obsLayer.kind !== 'group'
    ? props.obsLayer.name
    : null,
);
const filters = useObsSourceFilters(channelId, filterSource);

const obsItems = computed<KeyValueItem[]>(() => {
  const layer = props.obsLayer;

  if (layer === null)
    return [];

  return [
    { label: t(`${base}.obs.kind`), value: t(`${base}.obs.kinds.${layer.kind}`) },
    { label: t(`${base}.obs.inputKind`), value: layer.inputKind },
    { label: t(`${base}.obs.shown`), value: t(layer.shown
      ? `${base}.yes`
      : `${base}.no`) },
    { label: t(`${base}.obs.locked`), value: t(layer.locked
      ? `${base}.yes`
      : `${base}.no`) },
  ];
});

// The test sends the bot's own sample to this overlay: on the canvas here and in OBS.
const testEvent = useTestWidgetEvent(channelId);
const testNote = ref<string | null>(null);

async function sendTest(eventType: string): Promise<void> {
  if (props.widget === null) return;

  testNote.value = null;

  try {
    const answer: WidgetTestResult = await testEvent.mutateAsync({
      widgetId: props.widget.id,
      eventType,
    });

    testNote.value = answer.delivered
      ? t(`${base}.events.sent`, { event: plainEvent(eventType) })
      : t(`${base}.events.notListening`);
  } catch (error) {
    testNote.value = errorText(error, t);
  }
}
</script>

<template>
  <section
    class="flex min-h-0 w-80 shrink-0 flex-col gap-1 overflow-hidden rounded-xl border bg-card p-2"
    :aria-label="$t(`${base}.title`)"
    data-ve-inspector
  >
    <header class="flex h-9 shrink-0 items-center gap-2 pl-2">
      <h2 class="min-w-0 flex-1 truncate text-sm font-semibold">
        {{ widget?.name ?? obsLayer?.name ?? $t(`${base}.title`) }}
      </h2>
      <Button
        v-if="changed"
        variant="ghost"
        size="sm"
        data-ve-reset
        @click="emit('reset')"
      >
        {{ $t(`${base}.reset`) }}
      </Button>
    </header>

    <div class="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-2 pb-2">
      <EmptyState
        v-if="!widget && !obsLayer"
        bare
        :description="$t(`${base}.nothing`)"
      />

      <template v-if="placement">
        <section class="flex flex-col gap-2" data-ve-layout>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.layout`) }}</h3>
          <div class="grid grid-cols-2 gap-2">
            <div v-for="field in FIELDS" :key="field" class="flex flex-col gap-1">
              <Label :for="`ve-${field}`" class="text-xs">{{ $t(`${base}.fields.${field}`) }}</Label>
              <Input
                :id="`ve-${field}`"
                type="number"
                class="h-8"
                :model-value="placement[field]"
                :data-ve-field="field"
                @update:model-value="setField(field, $event)"
              />
            </div>
          </div>
          <LabeledSwitch v-model="visible" :label="$t(`${base}.visible`)" />
        </section>

        <section class="flex flex-col gap-2" data-ve-padding>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.padding`) }}</h3>
          <div class="grid grid-cols-4 gap-2">
            <div v-for="side in SIDES" :key="side" class="flex flex-col gap-1">
              <Label :for="`ve-pad-${side}`" class="text-xs">{{ $t(`${base}.sides.${side}`) }}</Label>
              <Input
                :id="`ve-pad-${side}`"
                type="number"
                min="0"
                class="h-8"
                :model-value="placement.padding[side]"
                :data-ve-padding-side="side"
                @update:model-value="setPadding(side, $event)"
              />
            </div>
          </div>
        </section>

        <!-- A capture's look, as OBS crop, mask and blur filters would set it; shown on the test video. -->
        <section v-if="capture" class="flex flex-col gap-2" data-ve-capture-look>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.crop`) }}</h3>
          <div class="grid grid-cols-4 gap-2">
            <div v-for="side in SIDES" :key="side" class="flex flex-col gap-1">
              <Label :for="`ve-crop-${side}`" class="text-xs">{{ $t(`${base}.sides.${side}`) }}</Label>
              <Input
                :id="`ve-crop-${side}`"
                type="number"
                min="0"
                class="h-8"
                :model-value="placement.crop[side]"
                :data-ve-crop-side="side"
                @update:model-value="setCrop(side, $event)"
              />
            </div>
          </div>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.mask.title`) }}</h3>
          <SegmentedControl
            v-model="mask"
            class="self-start"
            :label="$t(`${base}.mask.title`)"
            :options="maskOptions"
            data-ve-mask
          />
          <div class="flex flex-col gap-1">
            <Label for="ve-blur" class="text-xs">{{ $t(`${base}.blur`) }}</Label>
            <Input
              id="ve-blur"
              type="number"
              min="0"
              class="h-8 w-24"
              :model-value="placement.blur"
              data-ve-blur
              @update:model-value="setBlur($event)"
            />
          </div>
        </section>

        <section v-if="pickedCount >= 2 || linkedCount >= 2" class="flex flex-col gap-2" data-ve-link>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.link.title`) }}</h3>
          <template v-if="pickedCount >= 2">
            <p class="text-sm text-muted-foreground">{{ $t(`${base}.link.picked`, { count: pickedCount }) }}</p>
            <!-- Linking is the one task of a multi-pick, so it is this group's primary action. -->
            <Button size="sm" class="self-start" data-ve-link-action @click="emit('link')">
              {{ $t(`${base}.link.action`) }}
            </Button>
          </template>
          <template v-else>
            <p class="text-sm text-muted-foreground">{{ $t(`${base}.link.linked`, { count: linkedCount }) }}</p>
            <Button variant="outline"
                    size="sm"
                    class="self-start"
                    data-ve-unlink
                    @click="emit('unlink')"
            >
              {{ $t(`${base}.link.unlink`) }}
            </Button>
          </template>
        </section>

      </template>

      <template v-if="widget">
        <section class="flex flex-col gap-2" data-ve-events>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.events.title`) }}</h3>
          <p v-if="widget.eventSubscriptions.length === 0" class="text-sm text-muted-foreground">
            {{ $t(`${base}.events.none`) }}
          </p>
          <div v-else class="flex flex-wrap gap-2">
            <Button
              v-for="event in widget.eventSubscriptions"
              :key="event"
              variant="outline"
              size="sm"
              :disabled="testEvent.isPending.value"
              data-ve-test
              @click="sendTest(event)"
            >
              <Play aria-hidden="true" />
              {{ plainEvent(event) }}
            </Button>
          </div>
          <p v-if="testNote" role="status" class="text-sm text-muted-foreground" data-ve-test-note>{{ testNote }}</p>
        </section>

        <section class="flex flex-col gap-2" data-ve-settings>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.settings`) }}</h3>
          <KeyValueList v-if="settingItems.length > 0" :items="settingItems" />
          <p v-else class="text-sm text-muted-foreground">{{ $t(`${base}.noSettings`) }}</p>
        </section>
      </template>

      <template v-if="obsLayer">
        <InlineNotice v-if="obsLayer.kind === 'group'" tone="info" compact data-ve-group-note>
          {{ $t(`${base}.obs.groupNote`) }}
        </InlineNotice>
        <KeyValueList :items="obsItems" />
        <section v-if="filterSource" class="flex flex-col gap-2" data-ve-filters>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.obs.filters`) }}</h3>
          <p v-if="filters.isPending.value" class="text-sm text-muted-foreground">{{ $t(`${base}.loading`) }}</p>
          <p v-else-if="filters.isError.value" class="text-sm text-muted-foreground">{{ $t(`${base}.obs.filtersFailed`) }}</p>
          <p v-else-if="(filters.data.value ?? []).length === 0" class="text-sm text-muted-foreground">
            {{ $t(`${base}.obs.noFilters`) }}
          </p>
          <ul v-else class="flex flex-col gap-1 text-sm">
            <li
              v-for="filter in filters.data.value ?? []"
              :key="filter.name"
              class="flex items-center justify-between gap-2"
            >
              <span class="truncate" :class="!filter.enabled && 'text-muted-foreground line-through'">{{ filter.name }}</span>
              <span class="shrink-0 text-xs text-muted-foreground">{{ (filter as ObsFilter).kind }}</span>
            </li>
          </ul>
        </section>
      </template>
    </div>
  </section>
</template>
