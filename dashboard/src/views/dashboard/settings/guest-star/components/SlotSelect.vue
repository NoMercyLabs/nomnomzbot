<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Chooses one of the slots the channel has. A new guest can take a free slot only. A guest who moves can also take
// the slot of someone else; the choice then names who they swap with.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useGuestStarSettings, type GuestStarGuest } from '@/api/guestStar';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const props = defineProps<{
  guests: readonly GuestStarGuest[];
  // The guest who moves. Without one the slot is for a new guest.
  mover?: GuestStarGuest | null;
}>();

const slotId = defineModel<string>({ required: true });

defineOptions({ inheritAttrs: false });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const settings = useGuestStarSettings(channelId);

function choicesOf(slot: string): Choice[] {
  const holder = props.guests.find((guest) => guest.slotId === slot);

  if (holder === undefined)
    return [{ value: slot, label: t('dashboard.settings.guestStar.slots.slot', { slot }) }];

  if (!props.mover || holder.slotId === props.mover.slotId)
    return [];

  return [{
    value: slot,
    label: t('dashboard.settings.guestStar.slots.slotSwap', { slot, name: holder.userDisplayName }),
  }];
}

const options = computed<Choice[]>(() =>
  Array.from({ length: Number(settings.data.value?.slotCount ?? 0) }, (_, index) =>
    String(index + 1))
    .flatMap(choicesOf));
</script>

<template>
  <InlineNotice
    v-if="settings.isError.value"
    tone="error"
    compact
    :error="settings.error.value"
    :on-retry="() => void settings.refetch()"
  >
    {{ $t('dashboard.settings.guestStar.slots.slotsFailed') }}
  </InlineNotice>
  <EmptyState
    v-else-if="settings.isSuccess.value && options.length === 0"
    bare
    data-no-slot
    :description="$t('dashboard.settings.guestStar.slots.noSlot')"
  />
  <OptionSelect
    v-else
    v-model="slotId"
    v-bind="$attrs"
    :options="options"
    :placeholder="$t('dashboard.settings.guestStar.slots.slotPlaceholder')"
    :disabled="settings.isPending.value"
  />
</template>
