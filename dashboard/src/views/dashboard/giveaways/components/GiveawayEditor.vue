<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open giveaway beside the list: the steps that fit its status (open, close, draw) in the head, its winners
// first, then its settings, then its entries. Unsaved settings hold the steps back, so a draw never runs on old rules.
// Each step asks first and names how many entries it acts on.
import { computed, ref, type Component } from 'vue';
import { useI18n } from 'vue-i18n';

import Dices from '~icons/nnz/dices';
import Lock from '~icons/nnz/locked';
import Play from '~icons/nnz/play';

import {
  fetchGiveawayBlastRadius,
  useGiveawayAction,
  useSaveGiveaway,
  type Giveaway,
  type GiveawayAction,
} from '@/api/giveaways';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import { draftFromForm, formFromGiveaway, formProblem, type GiveawayForm } from '../giveawayForm';
import { actionsFor } from '../giveawayStatus';
import { useGiveawayBlast } from '../useGiveawayBlast';
import GiveawayEntries from './GiveawayEntries.vue';
import GiveawayFields from './GiveawayFields.vue';
import GiveawayWinners from './GiveawayWinners.vue';

const props = defineProps<{ giveaway: Giveaway }>();

defineEmits<{ remove: [] }>();

const { t, n } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveGiveaway(channelId);
const change = useGiveawayAction(channelId);
const blastLines = useGiveawayBlast();

const icons = {
  open: Play,
  close: Lock,
  draw: Dices,
} as const satisfies Record<GiveawayAction, Component>;

// Only a giveaway nobody can enter right now is edited; an open or drawn one keeps its rules.
const unlocked = computed<boolean>(() => ['draft', 'closed'].includes(props.giveaway.status));
const steps = computed<GiveawayAction[]>(() => actionsFor(props.giveaway.status));

// The last step is the one the status leads to; the earlier steps stay quiet.
function variantOf(action: GiveawayAction): 'default' | 'outline' {
  return steps.value.at(-1) === action
    ? 'default'
    : 'outline';
}

function problemText(form: GiveawayForm): string | undefined {
  const problem = formProblem(form);

  return problem === undefined
    ? undefined
    : t(`dashboard.giveaways.dialog.problem.${problem}`);
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<GiveawayForm>({
  saved: () => formFromGiveaway(props.giveaway),
  problem: problemText,
  send: (draft) => save.mutateAsync({ existing: props.giveaway, draft: draftFromForm(draft) }),
});

const asking = ref<GiveawayAction | null>(null);

// How many entries the step acts on; a draw also says how many winners it takes.
const askedCounts = computed<string[]>(() => {
  const entries = Number(props.giveaway.entryCount);
  const winners = Number(props.giveaway.winnerCount);
  const lines = [
    t('dashboard.giveaways.confirm.entries', { count: entries, shown: n(entries) }),
  ];

  if (asking.value === 'draw') {
    lines.push(t('dashboard.giveaways.winnerCount', { count: winners, shown: n(winners) }));
  }

  return lines;
});

// The words of the confirm for the step that was pressed.
const question = computed(() => {
  const step = asking.value;

  if (step === null)
    return null;

  return {
    title: t(`dashboard.giveaways.confirm.${step}Title`, { title: props.giveaway.title }),
    description: t(`dashboard.giveaways.confirm.${step}Description`),
    action: t(`dashboard.giveaways.action.${step}`),
  };
});

function askOpen(open: boolean): void {
  if (!open) {
    asking.value = null;
  }
}

async function run(action: GiveawayAction): Promise<void> {
  await attempt(async () => {
    await change.mutateAsync({ id: props.giveaway.id, action });
  });
}

function confirmStep(): void {
  const action = asking.value;

  asking.value = null;

  if (action !== null) {
    void run(action);
  }
}

async function countConsequences(): Promise<string[]> {
  return blastLines(await fetchGiveawayBlastRadius(props.giveaway.id));
}
</script>

<template>
  <ResourceEditor
    data-giveaway-editor
    :title="giveaway.title"
    :writable="can('giveaways:write') && unlocked"
    :deletable="can('giveaways:write')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.giveaways.delete.title', { title: giveaway.title })"
    :confirm-description="$t('dashboard.giveaways.delete.description')"
    :confirm-action="$t('dashboard.giveaways.delete.action')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template v-if="can('giveaways:write') && steps.length > 0" #actions>
      <Button
        v-for="action in steps"
        :key="action"
        type="button"
        size="sm"
        :variant="variantOf(action)"
        :data-giveaway-action="action"
        :loading="change.isPending.value && change.variables.value?.action === action"
        :disabled="change.isPending.value"
        :disabled-reason="dirtyCount > 0 ? $t('common.off.saveFirst') : undefined"
        @click="asking = action"
      >
        <component :is="icons[action]" aria-hidden="true" />
        {{ $t(`dashboard.giveaways.action.${action}`) }}
      </Button>
    </template>
    <template v-if="giveaway.status !== 'draft'" #before>
      <GiveawayWinners :giveaway-id="giveaway.id" />
    </template>
    <p v-if="!unlocked" class="text-sm text-muted-foreground">
      {{ $t("dashboard.giveaways.rulesLocked") }}
    </p>
    <GiveawayFields v-model:form="form" />
    <template v-if="giveaway.status !== 'draft'" #after>
      <GiveawayEntries :giveaway-id="giveaway.id" />
    </template>
  </ResourceEditor>
  <ConfirmDialog
    :open="question !== null"
    tone="default"
    :title="question?.title ?? ''"
    :description="question?.description"
    :consequences="askedCounts"
    :action="question?.action ?? ''"
    @update:open="askOpen"
    @confirm="confirmStep"
  />
</template>
