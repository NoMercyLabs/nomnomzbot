<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How text looks for this person on every page. There is no server endpoint for it: the options live in
// this browser (useReadability) and apply at once, so the footer says "saved on this device".
import { computed, type ComputedRef } from 'vue';
import { useI18n } from 'vue-i18n';

import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Slider } from '@/components/ui/slider';
import {
  readabilityDefaults,
  readabilitySizeMax,
  readabilitySizeMin,
  useReadability,
  type Readability,
  type ReadabilityPreset,
  type UseReadability,
} from '@/composables/useReadability';
import { defaultThemeChoice, themeChoice, type ThemeChoice } from '@/composables/useTheme';

import ActionRow from '@/components/layout/ActionRow.vue';

const { t } = useI18n();
const { settings, activePreset, applyPreset }: UseReadability = useReadability();

interface Choice<T extends string> {
  value: T;
  label: string;
}

const themes = computed<Choice<ThemeChoice>[]>(() => [
  { value: 'dark', label: t('dashboard.settings.readability.theme.dark') },
  { value: 'light', label: t('dashboard.settings.readability.theme.light') },
  { value: 'device', label: t('dashboard.settings.readability.theme.device') },
]);
const presets = computed<Choice<ReadabilityPreset>[]>(() => [
  { value: 'default', label: t('dashboard.settings.readability.presets.default') },
  { value: 'dyslexia', label: t('dashboard.settings.readability.presets.dyslexia') },
  { value: 'contrast', label: t('dashboard.settings.readability.presets.contrast') },
]);
const fonts = computed<Choice<Readability['font']>[]>(() => [
  { value: 'system', label: t('dashboard.settings.readability.font.system') },
  { value: 'hyperlegible', label: t('dashboard.settings.readability.font.hyperlegible') },
  { value: 'lexend', label: t('dashboard.settings.readability.font.lexend') },
]);
const lineSpacings: ComputedRef<Choice<Readability['lh']>[]> = computed<
  Choice<Readability['lh']>[]
>(() => [
  { value: 'normal', label: t('dashboard.settings.readability.lineSpacing.normal') },
  { value: 'wide', label: t('dashboard.settings.readability.lineSpacing.wide') },
  { value: 'wider', label: t('dashboard.settings.readability.lineSpacing.wider') },
]);
const spacings: ComputedRef<Choice<Readability['spacing']>[]> = computed<
  Choice<Readability['spacing']>[]
>(() => [
  { value: 'normal', label: t('dashboard.settings.readability.spacing.normal') },
  { value: 'wide', label: t('dashboard.settings.readability.spacing.wide') },
]);
const densities: ComputedRef<Choice<Readability['density']>[]> = computed<
  Choice<Readability['density']>[]
>(() => [
  { value: 'compact', label: t('dashboard.settings.readability.density.compact') },
  { value: 'comfortable', label: t('dashboard.settings.readability.density.comfortable') },
  { value: 'touch', label: t('dashboard.settings.readability.density.touch') },
]);

// Every option says what it is when nobody changed it; the value comes from the defaults, never typed here.
function labelOf<T extends string>(choices: Choice<T>[], value: T): string {
  return choices.find((choice) => choice.value === value)?.label ?? value;
}

function withDefault(help: string | undefined, value: string): string {
  const note = t('dashboard.settings.readability.defaultIs', { value });

  return help
    ? `${help} ${note}`
    : note;
}

const base = 'dashboard.settings.readability';

function stateOf(on: boolean): string {
  return on
    ? t(`${base}.state.on`)
    : t(`${base}.state.off`);
}

// Reduce motion is a switch: off follows the system, on always reduces.
const reduceMotion = computed<boolean>({
  get: () => settings.value.motion === 'reduce',
  set: (on) => {
    settings.value = {
      ...settings.value,
      motion: on
        ? 'reduce'
        : 'system',
    };
  },
});

const help = computed(() => {
  const defaults: Readability = readabilityDefaults;

  return {
    theme: withDefault(
      t(`${base}.theme.description`),
      labelOf(themes.value, defaultThemeChoice),
    ),
    font: withDefault(t(`${base}.font.description`), labelOf(fonts.value, defaults.font)),
    size: withDefault(
      t(`${base}.size.description`),
      t(`${base}.size.value`, { size: defaults.size }),
    ),
    lineSpacing: withDefault(undefined, labelOf(lineSpacings.value, defaults.lh)),
    spacing: withDefault(
      t(`${base}.spacing.description`),
      labelOf(spacings.value, defaults.spacing),
    ),
    contrast: withDefault(t(`${base}.contrast.description`), stateOf(defaults.contrast)),
    motion: withDefault(
      t(`${base}.motion.description`),
      stateOf(defaults.motion === 'reduce'),
    ),
    density: withDefault(
      t(`${base}.density.description`),
      labelOf(densities.value, defaults.density),
    ),
  };
});

function setSize(next: number[] | undefined): void {
  const size = next?.[0];

  if (size !== undefined) {
    settings.value = { ...settings.value, size };
  }
}
</script>

<template>
  <PanelCard
    data-view="readability"
    class="flex-none"
    pad
    :title="$t('dashboard.settings.readability.title')"
    :description="$t('dashboard.settings.readability.description')"
  >
    <!-- grid-cols-1: a wide control scrolls inside its own box instead of widening the whole panel. -->
    <div class="grid grid-cols-1 gap-6">
      <!-- Above the presets: a preset sets everything below it, and never the theme. -->
      <section class="grid grid-cols-1 gap-2" aria-labelledby="rd-colors">
        <div>
          <h3 id="rd-colors" class="text-sm font-semibold">
            {{ $t("dashboard.settings.readability.theme.group") }}
          </h3>
        </div>
        <RowGroup>
          <ActionRow
            :title="$t('dashboard.settings.readability.theme.title')"
            :description="help.theme"
          >
            <SegmentedControl
              v-model="themeChoice"
              :label="$t('dashboard.settings.readability.theme.title')"
              :options="themes"
            />
          </ActionRow>
        </RowGroup>
      </section>

      <section class="grid grid-cols-1 gap-2" aria-labelledby="rd-presets">
        <div>
          <h3 id="rd-presets" class="text-sm font-semibold">
            {{ $t("dashboard.settings.readability.presets.title") }}
          </h3>
          <p class="text-sm text-muted-foreground">
            {{ $t("dashboard.settings.readability.presets.description") }}
          </p>
        </div>
        <div>
          <SegmentedControl
            :model-value="activePreset ?? 'default'"
            :none="activePreset === null"
            :label="$t('dashboard.settings.readability.presets.title')"
            :options="presets"
            @update:model-value="applyPreset"
          />
        </div>
      </section>

      <section class="grid grid-cols-1 gap-2" aria-labelledby="rd-text">
        <div>
          <h3 id="rd-text" class="text-sm font-semibold">
            {{ $t("dashboard.settings.readability.text.title") }}
          </h3>
          <p class="text-sm text-muted-foreground">
            {{ $t("dashboard.settings.readability.text.description") }}
          </p>
        </div>
        <div
          data-slot="readability-sample"
          class="rounded-xl border border-border bg-background p-4"
          aria-live="polite"
        >
          <!-- Dashboard text, not a chat line: the chat feed has its own Display options. -->
          <p data-sample-heading class="font-semibold">
            {{ $t("dashboard.settings.readability.sample.heading") }}
          </p>
          <p>{{ $t("dashboard.settings.readability.sample.body") }}</p>
          <p class="text-muted-foreground">
            {{ $t("dashboard.settings.readability.sample.pangram") }}
          </p>
        </div>
        <RowGroup>
          <ActionRow
            :title="$t('dashboard.settings.readability.font.title')"
            :description="help.font"
          >
            <SegmentedControl
              v-model="settings.font"
              :label="$t('dashboard.settings.readability.font.title')"
              :options="fonts"
            />
          </ActionRow>
          <ActionRow
            :title="$t('dashboard.settings.readability.size.title')"
            :description="help.size"
          >
            <Slider
              class="w-56 **:data-[slot=slider-track]:bg-border"
              :model-value="[settings.size]"
              :min="readabilitySizeMin"
              :max="readabilitySizeMax"
              :step="1"
              :aria-label="$t('dashboard.settings.readability.size.title')"
              @update:model-value="setSize"
            />
            <span class="min-w-11 text-right text-sm tabular-nums">{{
              $t("dashboard.settings.readability.size.value", { size: settings.size })
            }}</span>
          </ActionRow>
          <ActionRow
            :title="$t('dashboard.settings.readability.lineSpacing.title')"
            :description="help.lineSpacing"
          >
            <SegmentedControl
              v-model="settings.lh"
              :label="$t('dashboard.settings.readability.lineSpacing.title')"
              :options="lineSpacings"
            />
          </ActionRow>
          <ActionRow
            :title="$t('dashboard.settings.readability.spacing.title')"
            :description="help.spacing"
          >
            <SegmentedControl
              v-model="settings.spacing"
              :label="$t('dashboard.settings.readability.spacing.title')"
              :options="spacings"
            />
          </ActionRow>
        </RowGroup>
      </section>

      <section class="grid grid-cols-1 gap-2" aria-labelledby="rd-motion">
        <div>
          <h3 id="rd-motion" class="text-sm font-semibold">
            {{ $t("dashboard.settings.readability.contrastMotion.title") }}
          </h3>
        </div>
        <RowGroup>
          <SettingRow
            v-model="settings.contrast"
            :title="$t('dashboard.settings.readability.contrast.title')"
            :description="help.contrast"
          />
          <SettingRow
            v-model="reduceMotion"
            :title="$t('dashboard.settings.readability.motion.title')"
            :description="help.motion"
          />
        </RowGroup>
      </section>

      <section class="grid grid-cols-1 gap-2" aria-labelledby="rd-density">
        <div>
          <h3 id="rd-density" class="text-sm font-semibold">
            {{ $t("dashboard.settings.readability.density.title") }}
          </h3>
        </div>
        <RowGroup>
          <ActionRow
            :title="$t('dashboard.settings.readability.density.control')"
            :description="help.density"
          >
            <SegmentedControl
              v-model="settings.density"
              :label="$t('dashboard.settings.readability.density.title')"
              :options="densities"
            />
          </ActionRow>
        </RowGroup>
      </section>
    </div>
    <template #footer>
      <span class="text-sm text-muted-foreground">{{
        $t("dashboard.settings.readability.footer")
      }}</span>
    </template>
  </PanelCard>
</template>
