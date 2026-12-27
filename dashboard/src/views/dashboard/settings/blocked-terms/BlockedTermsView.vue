<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The words Twitch holds back from the channel's chat. Twitch owns the list, so the page reads it live and each
// change answers with the new list. Add is the one primary action; Remove is outline, and it has no confirm
// because adding the term again undoes it.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useAddBlockedTerm, useBlockedTerms, useRemoveBlockedTerm } from '@/api/blockedTerms';
import OwnPermissionNotice from '@/components/layout/OwnPermissionNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { describeError, ownPermissionOf } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();

const terms = useBlockedTerms(channelId);
const add = useAddBlockedTerm(channelId);
const remove = useRemoveBlockedTerm(channelId);

const draft = ref('');
const state = usePanelState(terms, (list: string[]) =>
  list.length === 0);
const missing = computed(() =>
  ownPermissionOf(terms.error.value));
const canEdit = computed<boolean>(() => can('moderation:blocklist:write'));
const trimmed = computed<string>(() => draft.value.trim());

function submit(): void {
  if (trimmed.value === '') return;

  add.mutate(trimmed.value, {
    onSuccess: (): void => {
      draft.value = '';
    },
    onError: (error: Error) =>
      toast.error(t('dashboard.settings.blockedTerms.addError', {
        reason: describeError(error, t),
      })),
  });
}

function drop(term: string): void {
  remove.mutate(term, {
    onError: (error: Error) =>
      toast.error(t('dashboard.settings.blockedTerms.removeError', {
        reason: describeError(error, t),
      })),
  });
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.blockedTerms.crumb')" data-page-body>
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.blockedTerms.explain") }}</p>
    <PanelCard
      v-if="canEdit"
      tier="lead"
      pad
      :title="$t('dashboard.settings.blockedTerms.addTitle')"
    >
      <form class="flex gap-2" data-add-form @submit.prevent="submit">
        <Input
          v-model="draft"
          data-term-input
          :aria-label="$t('dashboard.settings.blockedTerms.termLabel')"
          :placeholder="$t('dashboard.settings.blockedTerms.termPlaceholder')"
        />
        <Button type="submit" data-add :disabled="trimmed === '' || add.isPending.value">
          {{ $t("dashboard.settings.blockedTerms.add") }}
        </Button>
      </form>
    </PanelCard>
    <PanelCard
      :title="$t('dashboard.settings.blockedTerms.listTitle')"
      :state="missing ? 'ready' : state"
      :empty-text="$t('dashboard.settings.blockedTerms.empty')"
      :error-text="$t('dashboard.settings.blockedTerms.loadError')"
      @retry="terms.refetch()"
    >
      <OwnPermissionNotice v-if="missing" :permission="missing" />
      <RowGroup v-else>
        <SummaryRow v-for="term in terms.data.value" :key="term" :data-term="term" :title="term">
          <template v-if="canEdit" #trailing>
            <Button
              variant="outline"
              size="sm"
              :data-term-remove="term"
              :disabled="remove.isPending.value"
              @click="drop(term)"
            >
              {{ $t("dashboard.settings.blockedTerms.remove") }}
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>
    </PanelCard>
  </SettingsPageFrame>
</template>
