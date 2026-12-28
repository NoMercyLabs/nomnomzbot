<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The words Twitch holds back from the channel's chat. Twitch owns the list, so the page reads it live and reads
// it again after each change. Add is the one primary action; Remove is outline, and it has no confirm because
// adding the term again undoes it. A person looks for a word, so the loaded terms read alphabetically.
import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useAddBlockedTerm, useBlockedTerms, useRemoveBlockedTerm } from '@/api/blockedTerms';
import ListPanel from '@/components/layout/ListPanel.vue';
import OwnPermissionNotice from '@/components/layout/OwnPermissionNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePagedRows } from '@/composables/usePagedRows';
import { describeError, ownPermissionOf } from '@/lib/errors';
import { sortedByText } from '@/lib/order';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();

const search = ref('');
const typed = refDebounced(search, 300);
const terms = useBlockedTerms(channelId, typed);
const { rows, total, state } = usePagedRows(terms);
const listed = computed<string[]>(() => sortedByText(rows.value, (term) => term));
const add = useAddBlockedTerm(channelId);
const remove = useRemoveBlockedTerm(channelId);

const draft = ref('');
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
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.blockedTerms.crumb')" data-page-body>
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
        <Button
          type="submit"
          data-add
          :loading="add.isPending.value"
          :disabled-reason="trimmed === '' ? $t('common.off.fillIn') : undefined"
        >
          {{ $t("dashboard.settings.blockedTerms.add") }}
        </Button>
      </form>
    </PanelCard>
    <ListPanel
      v-model="search"
      one-of-several
      :title="$t('dashboard.settings.blockedTerms.listTitle')"
      :placeholder="missing
        ? undefined
        : $t('dashboard.settings.blockedTerms.search')"
      :count="missing
        ? undefined
        : $t('dashboard.settings.blockedTerms.count', { count: total })"
      :state="missing
        ? 'ready'
        : state"
      :refreshing="terms.isPlaceholderData.value"
      :searched="typed"
      :empty-title="$t('dashboard.settings.blockedTerms.emptyTitle')"
      :empty-text="$t('dashboard.settings.blockedTerms.empty')"
      :error-text="$t('dashboard.settings.blockedTerms.loadError')"
      :error="terms.error.value"
      @retry="terms.refetch()"
    >
      <OwnPermissionNotice v-if="missing" :permission="missing" />
      <template v-else>
        <SummaryRow v-for="term in listed" :key="term" :data-term="term" :title="term">
          <template v-if="canEdit" #trailing>
            <Button
              variant="outline"
              size="sm"
              :data-term-remove="term"
              :loading="remove.isPending.value && remove.variables.value === term"
              :disabled="remove.isPending.value"
              @click="drop(term)"
            >
              {{ $t("dashboard.settings.blockedTerms.remove") }}
            </Button>
          </template>
        </SummaryRow>
      </template>
      <template v-if="!missing && terms.hasNextPage.value" #footer>
        <ShowMoreFooter :remaining="total - rows.length" @more="terms.fetchNextPage()" />
      </template>
    </ListPanel>
  </SettingsPageFrame>
</template>
