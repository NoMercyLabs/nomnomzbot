<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import ClosedEye from '~icons/nnz/closed-eye';
import Play from '~icons/nnz/play';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useObsSourceFilters } from '@/api/obsSources';
import { useWidgetSchema, type Widget } from '@/api/widgets';
import EmptyState from '@/components/layout/EmptyState.vue';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { merge } from '@/lib/array';
import type { JsonObject } from '@/lib/json';
import { toTenths } from '@/lib/number';
import { humanize } from '@/lib/text';
import { plainEvent } from '@/views/dashboard/overlays/components/overlayKind';

import { usePreviewFires } from './previewFires';
import { useSampleLoops } from './sampleLoops';
import SettingReadoutRow from './SettingReadoutRow.vue';
import { settingReadouts, type SettingReadout } from './settingRows';
import WidgetPreviewPanel from './WidgetPreviewPanel.vue';
import { useEditorAccess } from './useEditorAccess';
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
const { can } = useCan();
const { canEditLayer } = useEditorAccess();

// A layout change needs the key its save needs: an OBS layer goes through OBS control, a widget through widgets.
const canEdit = computed(() => canEditLayer(props.obsLayer
  ? 'obs'
  : 'widget'));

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

// The widget's saved settings read out under its schema's labels: an object setting opens into one row per field.
const text = useLocalizedText();
const widgetId = computed<string | null>(() => props.widget?.id ?? null);
const schema = useWidgetSchema(channelId, widgetId);
const settingItems = computed<SettingReadout[]>(() => {
  const settings = (props.widget?.settings ?? {}) as JsonObject;

  return settingReadouts(settings, schema.data.value?.fields ?? [], text);
});

// A mocked layer carries its filter kinds from the scene collection; a live layer asks OBS for its filters.
const filterSource = computed<string | null>(() =>
  props.obsLayer && props.obsLayer.kind !== 'group' && props.obsLayer.filters === null
    ? props.obsLayer.name
    : null,
);
const filters = useObsSourceFilters(channelId, filterSource);

type FilterRow = {
  name: string;
  kind: string;
  enabled: boolean;
};

const filterRows = computed<FilterRow[]>(() => {
  const saved = props.obsLayer?.filters;

  if (saved)
    return saved.map((kind) => ({
      name: kind,
      kind,
      enabled: true,
    }));

  return (filters.data.value ?? []).map((filter) => ({
    name: filter.name,
    kind: filter.kind,
    enabled: filter.enabled,
  }));
});

const filterState = computed<'loading' | 'error' | 'ready'>(() => {
  if (filterSource.value === null || filters.isSuccess.value)
    return 'ready';

  return filters.isError.value
    ? 'error'
    : 'loading';
});

// The crop as OBS shows it: left, top, right, bottom in source pixels.
function cropText(layer: ObsLayer): string | null {
  const crop = layer.frame?.crop;

  return crop
    ? [crop.left, crop.top, crop.right, crop.bottom].join(' · ')
    : null;
}

// A group says how many items it holds; other layers give no row.
function groupRows(layer: ObsLayer): KeyValueItem[] {
  return layer.kind === 'group'
    ? [{ label: t(`${base}.obs.items`), value: layer.children.length }]
    : [];
}

// Where the layer sits on the canvas, as OBS has it.
function frameRows(layer: ObsLayer): KeyValueItem[] {
  const frame = layer.frame;

  if (!frame)
    return [];

  const position = `${Math.round(frame.x)}, ${Math.round(frame.y)}`;
  const size = `${Math.round(frame.width)} × ${Math.round(frame.height)}`;

  return [
    { label: t(`${base}.obs.position`), value: position },
    { label: t(`${base}.obs.size`), value: size },
    { label: t(`${base}.obs.rotation`), value: `${frame.rotation}°` },
    { label: t(`${base}.crop`), value: cropText(layer) },
  ];
}

const obsItems = computed<readonly KeyValueItem[]>(() => {
  const layer = props.obsLayer;

  if (layer === null)
    return [];

  return merge(groupRows(layer), frameRows(layer), stateRows(layer));
});

function stateRows(layer: ObsLayer): KeyValueItem[] {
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
}

// A test plays the event's sample once in the widget's frame on this canvas. It never reaches the bot, the live
// overlay or OBS.
const fires = usePreviewFires();
const onCanvas = computed<boolean>(() => props.widget !== null && fires.has(props.widget.id));
const testNote = ref<string | null>(null);

// Loop off: the widget waits for a Test click. Loop on: it plays its samples round and round on the canvas.
const loops = useSampleLoops();
const looping = computed<boolean>({
  get: () => props.widget !== null && loops.isOn(props.widget.id),
  set: (on: boolean) => {
    if (props.widget !== null) {
      loops.set(props.widget.id, on);
    }
  },
});

function playTest(eventType: string): void {
  if (props.widget === null) return;

  testNote.value = fires.fire(props.widget.id, eventType)
    ? t(`${base}.events.played`, { event: plainEvent(eventType) })
    : t(`${base}.events.noFrame`);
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
        v-if="changed && canEdit"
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

      <section v-if="widget" class="flex flex-col gap-2" data-ve-preview>
        <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.preview`) }}</h3>
        <WidgetPreviewPanel :widget="widget" />
      </section>

      <p
        v-if="placement && !canEdit"
        class="text-sm text-muted-foreground"
        data-ve-read-only
      >
        {{ $t(`${base}.readOnly`) }}
      </p>

      <template v-if="placement && canEdit">
        <section class="flex flex-col gap-2" data-ve-layout>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.layout`) }}</h3>
          <div class="grid grid-cols-2 gap-2">
            <Field v-for="name in FIELDS" :key="name" class="gap-1">
              <FieldLabel :for="`ve-${name}`" class="text-xs">{{ $t(`${base}.fields.${name}`) }}</FieldLabel>
              <NumberInput
                :id="`ve-${name}`"
                class="h-8"
                :step="0.1"
                :model-value="toTenths(placement[name])"
                :data-ve-field="name"
                @update:model-value="setField(name, $event)"
              />
            </Field>
          </div>
          <LabeledSwitch v-model="visible" :label="$t(`${base}.visible`)" />
        </section>

        <section class="flex flex-col gap-2" data-ve-padding>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.padding`) }}</h3>
          <div class="grid grid-cols-4 gap-2">
            <Field v-for="side in SIDES" :key="side" class="gap-1">
              <FieldLabel :for="`ve-pad-${side}`" class="text-xs">{{ $t(`${base}.sides.${side}`) }}</FieldLabel>
              <NumberInput
                :id="`ve-pad-${side}`"
                :min="0"
                class="h-8"
                :model-value="placement.padding[side]"
                :data-ve-padding-side="side"
                @update:model-value="setPadding(side, $event)"
              />
            </Field>
          </div>
        </section>

        <!-- A capture's look, as OBS crop, mask and blur filters would set it; shown on the test video. -->
        <section v-if="capture" class="flex flex-col gap-2" data-ve-capture-look>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.crop`) }}</h3>
          <div class="grid grid-cols-4 gap-2">
            <Field v-for="side in SIDES" :key="side" class="gap-1">
              <FieldLabel :for="`ve-crop-${side}`" class="text-xs">{{ $t(`${base}.sides.${side}`) }}</FieldLabel>
              <NumberInput
                :id="`ve-crop-${side}`"
                :min="0"
                class="h-8"
                :model-value="placement.crop[side]"
                :data-ve-crop-side="side"
                @update:model-value="setCrop(side, $event)"
              />
            </Field>
          </div>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.mask.title`) }}</h3>
          <SegmentedControl
            v-model="mask"
            class="self-start"
            :label="$t(`${base}.mask.title`)"
            :options="maskOptions"
            data-ve-mask
          />
          <Field class="gap-1">
            <FieldLabel for="ve-blur" class="text-xs">{{ $t(`${base}.blur`) }}</FieldLabel>
            <NumberInput
              id="ve-blur"
              :min="0"
              class="h-8 w-24!"
              :model-value="placement.blur"
              data-ve-blur
              @update:model-value="setBlur($event)"
            />
          </Field>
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

      <template v-if="widget && can('widget:read')">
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
              :disabled-reason="onCanvas ? undefined : $t('common.off.waitForData')"
              data-ve-test
              @click="playTest(event)"
            >
              <Play aria-hidden="true" />
              {{ plainEvent(event) }}
            </Button>
          </div>
          <LabeledSwitch
            v-if="widget.eventSubscriptions.length > 0"
            v-model="looping"
            :label="$t(`${base}.events.loop`)"
            :disabled="!onCanvas"
            data-ve-loop
          />
          <p v-if="testNote" role="status" class="text-sm text-muted-foreground" data-ve-test-note>{{ testNote }}</p>
        </section>

        <section class="flex flex-col gap-2" data-ve-settings>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.settings`) }}</h3>
          <div v-if="settingItems.length > 0" class="flex flex-col gap-1">
            <SettingReadoutRow
              v-for="setting in settingItems"
              :key="setting.key"
              :setting="setting"
            />
          </div>
          <p v-else class="text-sm text-muted-foreground">{{ $t(`${base}.noSettings`) }}</p>
        </section>
      </template>

      <template v-if="obsLayer">
        <section class="flex flex-col gap-2" data-ve-obs>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.obs.title`) }}</h3>
          <KeyValueList :items="obsItems" />
        </section>
        <section v-if="obsLayer.kind !== 'group'" class="flex flex-col gap-2" data-ve-filters>
          <h3 class="text-xs font-medium text-muted-foreground">{{ $t(`${base}.obs.filters`) }}</h3>
          <p v-if="filterState !== 'ready'" class="text-sm text-muted-foreground">
            {{ $t(filterState === 'loading' ? `${base}.loading` : `${base}.obs.filtersFailed`) }}
          </p>
          <p v-else-if="filterRows.length === 0" class="text-sm text-muted-foreground">
            {{ $t(`${base}.obs.noFilters`) }}
          </p>
          <ul v-else class="flex flex-col gap-1 text-sm">
            <li
              v-for="(filter, index) in filterRows"
              :key="`${index}-${filter.name}`"
              class="flex items-center gap-2"
              :class="!filter.enabled && 'text-muted-foreground'"
              :data-ve-filter-off="!filter.enabled || undefined"
            >
              <span class="min-w-0 flex-1 truncate">{{ filter.name }}</span>
              <ClosedEye v-if="!filter.enabled" class="size-4 shrink-0" role="img" :aria-label="$t(`${base}.obs.filterOff`)" />
              <span class="shrink-0 text-xs text-muted-foreground">{{ humanize(filter.kind) }}</span>
            </li>
          </ul>
        </section>
      </template>
    </div>
  </section>
</template>
