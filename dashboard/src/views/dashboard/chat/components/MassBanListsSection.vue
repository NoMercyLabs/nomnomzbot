<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The mass bans this moderator started, and in their own channel those of others: how each one went, and one press
// to take a whole list back in every channel.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useCurrentUser } from '@/api/auth';
import { useMassBanBatches, useTakeBackMassBan } from '@/api/massBanLists';
import { useRaidAssessments } from '@/api/modTools';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import FoldedSection from '@/components/layout/FoldedSection.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { usePanelState } from '@/composables/usePanelState';

import { massBanListsOf, type MassBanList } from '../massBanLists';
import MassBanListRow from './MassBanListRow.vue';

const props = defineProps<{ channelId: string | null }>();

const { t, n } = useI18n();
const open = ref(false);
const batches = useMassBanBatches(() => props.channelId);
const state = usePanelState(batches);
const takeBack = useTakeBackMassBan(() => props.channelId);
const user = useCurrentUser();
const raids = useRaidAssessments(() => props.channelId);

const lists = computed(() => massBanListsOf(batches.data.value ?? []));

const names = computed(() => {
  const known = raids.data.value ?? [];

  return new Map(known.map((raid) => [raid.raiderTwitchUserId, raid.raiderDisplayName]));
});

// The bot stores the name of the moderator with the list, not an id the page can compare.
const ownNames = computed(() => {
  const me = user.data.value;

  return me
    ? [me.username.toLowerCase(), me.displayName.toLowerCase()]
    : [];
});

function isOwn(list: MassBanList): boolean {
  return ownNames.value.includes(list.requestedBy.toLowerCase());
}

const confirming = ref(false);
const asked = ref<MassBanList | null>(null);

function ask(list: MassBanList): void {
  asked.value = list;
  confirming.value = true;
}

// A refusal keeps the dialog open, and the dialog shows the reason.
function confirm(): void {
  if (!asked.value) return;

  takeBack.mutate(asked.value.batchId, {
    onSuccess: ({ lifting, stopped, kept }) => {
      confirming.value = false;
      toast.success(t('dashboard.chat.modTools.massBanLists.result', {
        lifting: n(Number(lifting)),
        stopped: n(Number(stopped)),
        kept: n(Number(kept)),
      }));
    },
  });
}
</script>

<template>
  <p v-if="state === 'loading'" class="text-sm text-muted-foreground">
    {{ $t('dashboard.chat.modTools.massBanLists.loading') }}
  </p>
  <InlineNotice
    v-else-if="state === 'error'"
    tone="error"
    :error="batches.error.value"
    compact
    @retry="batches.refetch()"
  >
    {{ $t('dashboard.chat.modTools.massBanLists.loadFailed') }}
  </InlineNotice>
  <FoldedSection
    v-else
    v-model:open="open"
    name="mass-ban-lists"
    :title="$t('dashboard.chat.modTools.massBanLists.title')"
    :summary="$t('dashboard.chat.modTools.massBanLists.summary', { count: lists.length })"
  >
    <p v-if="lists.length === 0" class="text-xs text-muted-foreground">
      {{ $t('dashboard.chat.modTools.massBanLists.empty') }}
    </p>
    <ul v-else class="-my-3 divide-y divide-border">
      <MassBanListRow
        v-for="list in lists"
        :key="list.key"
        :list="list"
        :is-own="isOwn(list)"
        :names="names"
        @take-back="ask(list)"
      />
    </ul>
  </FoldedSection>
  <ConfirmDialog
    v-model:open="confirming"
    tone="default"
    :title="$t('dashboard.chat.modTools.massBanLists.confirm.title')"
    :description="$t('dashboard.chat.modTools.massBanLists.confirm.description', {
      count: asked?.channels.length ?? 0,
    })"
    :action="$t('dashboard.chat.modTools.massBanLists.takeBack')"
    :pending="takeBack.isPending.value"
    @confirm="confirm"
  />
</template>
