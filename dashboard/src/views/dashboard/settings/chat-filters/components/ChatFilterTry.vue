<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Tries a sample message against the filter as it is typed now. Nothing is saved or sent to chat.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useTestChatFilter } from '@/api/chatFilters';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import { toRequest, type ChatFilterDraft } from '../chatFilterDraft';

const props = defineProps<{ draft: ChatFilterDraft }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const tester = useTestChatFilter(channelId);

const sample = ref('');

function tryIt(): void {
  if (sample.value.trim() === '' || tester.isPending.value) return;

  const request = toRequest(props.draft, true);

  tester.mutate({
    filterType: request.filterType,
    pattern: request.pattern,
    terms: request.terms,
    linkPolicy: request.linkPolicy,
    sampleMessage: sample.value,
    isCaseSensitive: request.isCaseSensitive,
  });
}

const verdict = computed<string | null>(() => {
  if (tester.isError.value)
    return t('dashboard.settings.chatFilters.testError');

  const result = tester.data.value;

  if (!result)
    return null;

  if (result.compileError)
    return t('dashboard.settings.chatFilters.test.compileError', { reason: result.compileError });

  return result.isMatch
    ? t('dashboard.settings.chatFilters.test.match')
    : t('dashboard.settings.chatFilters.test.noMatch');
});
</script>

<template>
  <PanelCard
    bare
    :title="$t('dashboard.settings.chatFilters.test.title')"
    :description="$t('dashboard.settings.chatFilters.test.description')"
  >
    <div class="grid gap-3">
      <!-- Enter tries the message; inside the new-filter dialog it would otherwise save the filter. -->
      <Input
        v-model="sample"
        data-field="sample"
        :aria-label="$t('dashboard.settings.chatFilters.test.sample')"
        :placeholder="$t('dashboard.settings.chatFilters.test.sample')"
        @keydown.enter.prevent="tryIt"
      />
      <div class="flex flex-wrap items-center gap-3">
        <Button
          v-if="can('moderation:filter:write')"
          type="button"
          variant="outline"
          size="sm"
          data-action="try"
          :loading="tester.isPending.value"
          :disabled-reason="sample.trim() === '' ? $t('common.off.fillIn') : undefined"
          @click="tryIt"
        >
          {{ $t('dashboard.settings.chatFilters.test.run') }}
        </Button>
        <span v-if="verdict" data-verdict role="status" class="text-sm">{{ verdict }}</span>
      </div>
    </div>
  </PanelCard>
</template>
