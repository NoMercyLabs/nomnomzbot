<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One open invite. Twitch names only the id of the person, so the row reads the name and picture from the bot.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCommunityMember } from '@/api/community';
import type { GuestStarInvite } from '@/api/guestStar';
import PersonAvatar from '@/components/layout/PersonAvatar.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTime } from '@/composables/useTime';
import { personOn } from '@/lib/person';

// removing: this invite is being removed. waiting: any invite is, so no second removal can start.
const props = defineProps<{
  invite: GuestStarInvite;
  canRemove: boolean;
  removing: boolean;
  waiting?: boolean;
}>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const time = useTime();
const member = useCommunityMember(channelId, () =>
  personOn('twitch', props.invite.userId));

const name = computed<string>(() => {
  if (member.isPending.value)
    return '…';

  return member.data.value?.displayName ??
    t('dashboard.settings.guestStar.invites.nameNotKnown', { id: props.invite.userId });
});
const detail = computed<string>(() =>
  [
    member.data.value?.username,
    t('dashboard.settings.guestStar.invites.status', { status: props.invite.status }),
    t('dashboard.settings.guestStar.invites.invitedAt', { time: time.relative(props.invite.invitedAt) }),
  ].filter(Boolean).join(' · '));
</script>

<template>
  <SummaryRow :data-invite="invite.userId" :title="name" :detail="detail">
    <template #leading>
      <PersonAvatar :name="member.data.value?.displayName ?? '?'" :image-url="member.data.value?.profileImageUrl" />
    </template>
    <template v-if="canRemove" #trailing>
      <Button
        variant="ghost"
        size="sm"
        :data-invite-remove="invite.userId"
        :loading="removing"
        :disabled="waiting"
        @click="$emit('remove')"
      >
        {{ $t("dashboard.settings.guestStar.invites.remove") }}
      </Button>
    </template>
  </SummaryRow>
</template>
