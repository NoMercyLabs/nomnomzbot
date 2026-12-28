<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The accounts of one follow spike: how many, what happened, one Restore for all, and the accounts with their signs
// folded under it. The result line says how many came back and how many the platform refused, with the reason.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useRestoreFollowBots, type FollowBotBlock } from '@/api/spamCatches';
import FoldedSection from '@/components/layout/FoldedSection.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTime } from '@/composables/useTime';
import { errorText } from '@/lib/errors';

import { stateOf, type FollowBotGroup } from '../followBotGroup';
import { useSignNames } from '../useSignNames';

const props = defineProps<{ group: FollowBotGroup }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();
const signNames = useSignNames();
const restore = useRestoreFollowBots(channelId);

const open = ref(false);
const state = computed(() => stateOf(props.group));

const title = computed<string>(() => {
  const count = props.group.accounts.length;

  return props.group.partial
    ? t('dashboard.settings.spamCatches.followBots.atLeast', { count })
    : t('dashboard.settings.spamCatches.followBots.count', { count });
});

const context = computed<string>(() => {
  const [first] = props.group.accounts;
  const examined = Number(first.batchExamined);
  const spike = t('dashboard.settings.spamCatches.followBots.examined', { count: examined });

  return `${time.relative(first.blockedAt)} · ${spike}`;
});

// A partial group can hold blocked accounts on the next page, so it keeps its button.
const canRestore = computed<boolean>(() =>
  state.value === 'blocked' || state.value === 'mixed' || (state.value === 'restored' && props.group.partial));

const refusal = computed<string | undefined>(() =>
  restore.error.value
    ? errorText(restore.error.value, t)
    : undefined);

const stillBlocked = computed<number>(() => Number(restore.data.value?.failed ?? 0));
const stillHeld = computed<number>(() => Number(restore.data.value?.held ?? 0));

function heldSentence(count: number): string {
  return t('dashboard.settings.spamCatches.followBots.held', { count });
}

function restoredSentence(count: number): string {
  return t('dashboard.settings.spamCatches.followBots.restored', { count });
}

// "These accounts are restored" is not true for a held account, so a restored group with one gives the numbers.
const summary = computed<string>(() => {
  const { accounts } = props.group;
  const held = accounts.filter((account) => account.restoredAt && account.heldBy).length;
  const stateText = t(`dashboard.settings.spamCatches.followBots.state.${state.value}`);

  if (held === 0)
    return stateText;

  if (held === accounts.length)
    return heldSentence(held);

  const others = state.value === 'restored'
    ? restoredSentence(accounts.length - held)
    : stateText;

  return `${others} ${heldSentence(held)}`;
});

const result = computed<string | undefined>(() => {
  const answer = restore.data.value;

  if (!answer)
    return undefined;

  // The held accounts are part of the restored ones, but they are not free again.
  const free = Number(answer.restored) - stillHeld.value;
  const sentences = [restoredSentence(free)];

  if (stillHeld.value > 0) {
    sentences.push(heldSentence(stillHeld.value));
  }

  if (stillBlocked.value > 0) {
    const reason = answer.refusalReason ??
      t('dashboard.settings.spamCatches.followBots.noReason');

    sentences.push(t('dashboard.settings.spamCatches.followBots.stillBlocked', {
      count: stillBlocked.value,
      reason,
    }));
  }

  return sentences.join(' ');
});

const resultTone = computed(() =>
  stillBlocked.value > 0 || stillHeld.value > 0
    ? 'warning'
    : 'success');

// In a half-restored group each account says on which side it is.
function accountLine(account: FollowBotBlock): string {
  const side = account.restoredAt
    ? t('dashboard.settings.spamCatches.followBots.accountRestored')
    : t('dashboard.settings.spamCatches.followBots.accountBlocked');

  const held = account.restoredAt && account.heldBy
    ? t(`common.heldBy.${account.heldBy}`)
    : undefined;

  return [signNames(account.indicators), state.value === 'mixed' && side, held]
    .filter(Boolean)
    .join(' · ');
}
</script>

<template>
  <div :data-follow-bots="group.batchId">
    <SummaryRow
      :title="title"
      :detail="summary"
      :meta="context"
    >
      <template v-if="can('spam:detections:manage') && canRestore" #trailing>
        <Button
          variant="outline"
          size="sm"
          data-follow-bots-restore
          :loading="restore.isPending.value"
          @click="restore.mutate(group.batchId)"
        >
          {{ $t("dashboard.settings.spamCatches.followBots.restore") }}
        </Button>
      </template>
    </SummaryRow>
    <div class="flex flex-col gap-2 px-(--row-pad-x) pb-3">
      <InlineNotice
        v-if="refusal"
        compact
        tone="error"
        data-follow-bots-result
      >
        {{ refusal }}
      </InlineNotice>
      <InlineNotice
        v-else-if="result"
        compact
        :tone="resultTone"
        data-follow-bots-result
      >
        {{ result }}
      </InlineNotice>
      <FoldedSection
        v-model:open="open"
        name="follow-bots"
        :title="$t('dashboard.settings.spamCatches.followBots.accounts')"
        :summary="group.accounts[0].subjectUsername"
      >
        <ul class="flex flex-col gap-2 text-sm">
          <li v-for="account in group.accounts" :key="account.id" class="wrap-anywhere">
            <span class="block font-medium">{{ account.subjectUsername }}</span>
            <span class="block text-muted-foreground">{{ accountLine(account) }}</span>
          </li>
        </ul>
      </FoldedSection>
    </div>
  </div>
</template>
