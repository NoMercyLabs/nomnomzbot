<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Events group of the Display drawer: events in the chat on or off, and one switch per kind of event.
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';

import { eventGroups, type EventGroup } from '../chatEvents';
import { useChatEventDisplay } from '../eventDisplay';

const events = useChatEventDisplay();

function setShow(show: boolean): void {
  events.value = { ...events.value, show };
}

function setGroup(group: EventGroup, shown: boolean): void {
  const others = events.value.hidden.filter((hidden) =>
    hidden !== group);
  const hidden = shown
    ? others
    : [...others, group];

  events.value = { ...events.value, hidden };
}
</script>

<template>
  <section data-event-settings class="grid gap-1">
    <h3 class="px-1 text-sm font-medium text-muted-foreground">
      {{ $t('dashboard.chat.event.settings.title') }}
    </h3>
    <RowGroup>
      <SettingRow
        data-option="events"
        :title="$t('dashboard.chat.event.settings.show')"
        :description="$t('dashboard.chat.event.settings.showHelp')"
        :model-value="events.show"
        @update:model-value="setShow"
      />
      <template v-if="events.show">
        <SettingRow
          v-for="group in eventGroups"
          :key="group"
          :data-event-group="group"
          :title="$t(`dashboard.chat.event.settings.group.${group}`)"
          :model-value="!events.hidden.includes(group)"
          @update:model-value="setGroup(group, $event)"
        />
      </template>
    </RowGroup>
  </section>
</template>
