<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Put a ready guest, picked by name, into a free slot of the running session.
import { computed, ref, watch } from 'vue';

import type { ViewerOption } from '@/api/community';
import { useAssignGuestStarSlot, type GuestStarGuest } from '@/api/guestStar';
import FormDialog from '@/components/layout/FormDialog.vue';
import ViewerPicker from '@/components/layout/ViewerPicker.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import { useGuestStarFailure } from '../guestStarFailure';
import SlotSelect from './SlotSelect.vue';

const props = defineProps<{ sessionId: string; guests: readonly GuestStarGuest[] }>();
const open = defineModel<boolean>('open', { required: true });

const { reasonText } = useGuestStarFailure();
const { channelId } = useCurrentChannel();

const assign = useAssignGuestStarSlot(channelId);
const guest = ref<ViewerOption | null>(null);
const slotId = ref('');
const error = computed(() =>
  assign.error.value === null
    ? undefined
    : reasonText(assign.error.value));

watch(open, (isOpen) => {
  if (!isOpen) return;

  guest.value = null;
  slotId.value = '';
  assign.reset();
});

function submit(): void {
  if (guest.value === null) return;

  assign.mutate(
    {
      sessionId: props.sessionId,
      guestTwitchUserId: guest.value.id,
      slotId: slotId.value,
    },
    { onSuccess: () => {
      open.value = false;
    } },
  );
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.settings.guestStar.slots.assignTitle')"
    :description="$t('dashboard.settings.guestStar.slots.assignDescription')"
    :action="$t('dashboard.settings.guestStar.slots.assignAction')"
    :pending="assign.isPending.value"
    :disabled-reason="guest === null || slotId === '' ? $t('common.off.pick') : undefined"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="guest-star-assign-person">{{ $t("dashboard.settings.guestStar.slots.person") }}</FieldLabel>
      <ViewerPicker
        input-id="guest-star-assign-person"
        platform="twitch"
        :picked="guest"
        @pick="guest = $event"
      />
    </Field>
    <Field>
      <FieldLabel for="guest-star-assign-slot">{{ $t("dashboard.settings.guestStar.slots.slotId") }}</FieldLabel>
      <SlotSelect
        id="guest-star-assign-slot"
        v-model="slotId"
        data-field="slotId"
        :guests="guests"
      />
    </Field>
  </FormDialog>
</template>
