<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script lang="ts">
import type { Choice } from '@/components/layout/OptionSelect.vue';
import { merge } from '@/lib/array';

// The zone this browser reports, or an empty string when it reports none.
export function detectedZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone ?? '';
}

// The detected zone comes first under its own "Detected" label; every other zone follows once, by IANA id. A saved
// zone this browser does not list stays choosable, so opening the form never drops it.
export function timezoneChoices(
  zones: readonly string[],
  detected: string,
  current: string,
  detectedLabel: (zone: string) => string,
): Choice[] {
  const rest: Choice[] = zones
    .filter((zone) => zone !== detected)
    .map((zone) => ({ value: zone, label: zone }));
  const orphan: Choice[] = current === '' || current === detected || zones.includes(current)
    ? []
    : [{ value: current, label: current }];
  const first: Choice[] = detected === ''
    ? []
    : [{ value: detected, label: detectedLabel(detected) }];

  return [...merge(first, orphan, rest)];
}
</script>

<script setup lang="ts">
// A searchable timezone picker. The value is always the IANA id; an empty value shows the detected zone.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import OptionSelect from '@/components/layout/OptionSelect.vue';

defineProps<{ disabled?: boolean }>();

const model = defineModel<string>({ default: '' });

const { t } = useI18n();

const detected = detectedZone();

const options = computed(() =>
  timezoneChoices(
    Intl.supportedValuesOf('timeZone'),
    detected,
    model.value,
    (zone) => t('dashboard.settings.basics.timezone.detected', { zone }),
  ));

// An empty value stands for "follow this browser", so the picker shows the detected zone for it.
const shown = computed({
  get: () =>
    model.value === ''
      ? detected
      : model.value,
  set: (value: string) => {
    model.value = value;
  },
});
</script>

<template>
  <OptionSelect
    v-model="shown"
    searchable
    class="w-56"
    :options="options"
    :disabled="disabled"
    :placeholder="t('dashboard.settings.basics.timezone.placeholder')"
    :search-placeholder="t('dashboard.settings.basics.timezone.search')"
    :empty-text="t('dashboard.settings.basics.timezone.empty')"
    :aria-label="t('dashboard.settings.basics.timezone.title')"
  />
</template>
