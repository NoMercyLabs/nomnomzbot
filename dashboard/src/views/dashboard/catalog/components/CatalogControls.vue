<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Every kit family in every state it has, one panel per job. The families and their states are data in
// ./controls/families.ts.
// list-sort-exempt: a fixed reference page, grouped by job and ordered by name, not a list a person sorts.
import { computed, type Component } from 'vue';
import { useI18n } from 'vue-i18n';

import PanelCard from '@/components/layout/PanelCard.vue';
import { byText, sortedByText } from '@/lib/order';

import ActionSpecimen from './controls/ActionSpecimen.vue';
import ChoiceSpecimen from './controls/ChoiceSpecimen.vue';
import ControlRow from './controls/ControlRow.vue';
import DisplaySpecimen from './controls/DisplaySpecimen.vue';
import EntrySpecimen from './controls/EntrySpecimen.vue';
import FeedbackSpecimen from './controls/FeedbackSpecimen.vue';
import NavigationSpecimen from './controls/NavigationSpecimen.vue';
import OverlaySpecimen from './controls/OverlaySpecimen.vue';
import { CONTROL_FAMILIES, type ControlJob } from './controls/families';

const { t } = useI18n();

const specimens = {
  action: ActionSpecimen,
  choice: ChoiceSpecimen,
  display: DisplaySpecimen,
  entry: EntrySpecimen,
  feedback: FeedbackSpecimen,
  navigation: NavigationSpecimen,
  overlay: OverlaySpecimen,
} as const satisfies Record<ControlJob, Component>;

const jobs = computed(() => {
  const names = Object.keys(specimens) as ControlJob[];
  const groups = names.map((job) => ({
    job,
    title: t(`dashboard.catalog.controls.job.${job}`),
    families: sortedByText(
      CONTROL_FAMILIES.filter((entry) => entry.job === job),
      (entry) => entry.family,
    ),
  }));

  return groups.sort(byText((group) => group.title));
});
</script>

<template>
  <section data-catalog="controls" class="grid gap-4">
    <PanelCard v-for="group in jobs" :key="group.job" :title="group.title" pad>
      <ul class="divide-y">
        <ControlRow v-for="entry in group.families" :key="entry.family" :entry="entry">
          <template #default="{ state }">
            <component :is="specimens[group.job]" :family="entry.family" :state="state" />
          </template>
        </ControlRow>
      </ul>
    </PanelCard>
  </section>
</template>
