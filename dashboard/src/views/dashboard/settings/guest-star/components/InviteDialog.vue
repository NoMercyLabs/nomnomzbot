<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Invite a person to the running session, picked by name. Guest Star is on Twitch, so only Twitch people show.
import { computed, ref, watch } from 'vue';

import type { ViewerOption } from '@/api/community';
import { useInviteGuestStarGuest } from '@/api/guestStar';
import FormDialog from '@/components/layout/FormDialog.vue';
import ViewerPicker from '@/components/layout/ViewerPicker.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import { useGuestStarFailure } from '../guestStarFailure';

const props = defineProps<{ sessionId: string }>();
const open = defineModel<boolean>('open', { required: true });

const { reasonText } = useGuestStarFailure();
const { channelId } = useCurrentChannel();

const invite = useInviteGuestStarGuest(channelId);
const guest = ref<ViewerOption | null>(null);
const error = computed(() =>
  invite.error.value === null
    ? undefined
    : reasonText(invite.error.value));

watch(open, (isOpen) => {
  if (!isOpen) return;

  guest.value = null;
  invite.reset();
});

function submit(): void {
  if (guest.value === null) return;

  invite.mutate(
    { sessionId: props.sessionId, guestTwitchUserId: guest.value.id },
    { onSuccess: () => {
      open.value = false;
    } },
  );
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.settings.guestStar.invites.dialogTitle')"
    :description="$t('dashboard.settings.guestStar.invites.dialogDescription')"
    :action="$t('dashboard.settings.guestStar.invites.send')"
    :pending="invite.isPending.value"
    :disabled-reason="guest === null ? $t('common.off.pick') : undefined"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="guest-star-invite-person">{{ $t("dashboard.settings.guestStar.invites.person") }}</FieldLabel>
      <ViewerPicker
        input-id="guest-star-invite-person"
        platform="twitch"
        :picked="guest"
        @pick="guest = $event"
      />
    </Field>
  </FormDialog>
</template>
