<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The settings of a giveaway, shared by the New dialog and the editor: how viewers enter, who may enter, how many
// win and what they get. Every setting the API takes has a control here.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCodePools } from '@/api/giveaways';
import { levelOf } from '@/api/permissions';
import { gameStandings, type GameStanding } from '@/api/vocabulary';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { withStoredChoice } from '@/components/layout/storedChoice';
import TargetPicker from '@/components/layout/TargetPicker.vue';
import { Field, FieldInfo, FieldLabel, FieldLegend, FieldSet } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCan, useChannelIdWhen } from '@/composables/useCan';

import { entryModes, prizeModes, type GiveawayForm } from '../giveawayForm';

const form = defineModel<GiveawayForm>('form', { required: true });

type NumberKey = {
  [Key in keyof GiveawayForm]: GiveawayForm[Key] extends string ? Key : never;
}[keyof GiveawayForm];

const eligibilityFields = [
  'minWatchMinutes',
  'minAccountAgeDays',
] as const satisfies readonly NumberKey[];

const ticketFields = ['subT1', 'subT2', 'subT3', 'vip'] as const satisfies readonly NumberKey[];

const { can } = useCan();
const pools = useCodePools(useChannelIdWhen('giveaways:codes:read'));
const shownPrizeModes = computed(() =>
  prizeModes.filter((mode) => mode !== 'code_pool' || can('giveaways:codes:read')));

const isKeyword = computed<boolean>(() => form.value.entryMode === 'keyword');

const { t } = useI18n();

// The bot stores the lowest standing as its level. Everyone means no rule, so it travels as an empty value.
function standingValue(standing: GameStanding): string {
  return standing === 'Everyone'
    ? ''
    : String(levelOf(standing));
}

// A level between two standings, typed before this was a choice, stays as it is.
const standingChoices = computed(() => {
  const listed = gameStandings.map((standing) => ({
    value: standingValue(standing),
    label: t(`dashboard.giveaways.dialog.who.standings.${standing.toLowerCase()}`),
  }));
  const stored = form.value.minStandingLevel;

  return withStoredChoice(
    listed,
    stored,
    t('dashboard.giveaways.dialog.who.standings.other', { level: stored }),
  );
});
</script>

<template>
  <Field>
    <FieldLabel for="giveaway-title">{{ $t("dashboard.giveaways.dialog.title") }}</FieldLabel>
    <Input id="giveaway-title"
           v-model="form.title"
           required
           data-giveaway-title
           autocomplete="off"
    />
  </Field>

  <FieldSet class="gap-3">
    <FieldLegend variant="label">{{ $t("dashboard.giveaways.dialog.entry.legend") }}</FieldLegend>
    <Field>
      <FieldLabel for="giveaway-entry-mode">{{
        $t("dashboard.giveaways.dialog.entry.mode")
      }}</FieldLabel>
      <Select v-model="form.entryMode">
        <SelectTrigger id="giveaway-entry-mode" data-giveaway-entry-mode class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="mode in entryModes" :key="mode" :value="mode">
            {{ $t(`dashboard.giveaways.dialog.entry.modes.${mode}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field v-if="isKeyword">
      <FieldLabel for="giveaway-keyword">{{ $t("dashboard.giveaways.dialog.keyword") }}</FieldLabel>
      <Input id="giveaway-keyword" v-model="form.keyword" data-giveaway-keyword autocomplete="off" />
    </Field>
    <div class="grid grid-cols-2 gap-3">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="giveaway-entry-cost">{{
            $t("dashboard.giveaways.dialog.entry.cost")
          }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.giveaways.dialog.entry.costHelp") }}</FieldInfo>
        </div>
        <NumberInput
          id="giveaway-entry-cost"
          v-model="form.entryCost"
          data-giveaway-entry-cost
          as-text
          optional
          :min="0"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="giveaway-max-entries">{{
            $t("dashboard.giveaways.dialog.entry.maxPerUser")
          }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.giveaways.dialog.entry.maxPerUserHelp") }}</FieldInfo>
        </div>
        <NumberInput
          id="giveaway-max-entries"
          v-model="form.maxEntriesPerUser"
          data-giveaway-max-entries
          as-text
          :min="1"
        />
      </Field>
    </div>
  </FieldSet>

  <FieldSet class="gap-3">
    <FieldLegend variant="label">{{ $t("dashboard.giveaways.dialog.who.legend") }}</FieldLegend>
    <LabeledSwitch
      v-if="can('giveaways:write')"
      v-model="form.requireSub"
      waits
      data-giveaway-require-sub
      :label="$t('dashboard.giveaways.dialog.who.requireSub')"
    />
    <LabeledSwitch
      v-if="can('giveaways:write')"
      v-model="form.excludeModerators"
      waits
      data-giveaway-exclude-moderators
      :label="$t('dashboard.giveaways.dialog.who.excludeModerators')"
    />
    <LabeledSwitch
      v-if="can('giveaways:write')"
      v-model="form.requires18Plus"
      waits
      data-giveaway-requires-18-plus
      :label="$t('dashboard.giveaways.dialog.who.requires18Plus')"
      :help="$t('dashboard.giveaways.dialog.who.requires18PlusHelp')"
    />
    <Field>
      <FieldLabel for="giveaway-min-standing">{{
        $t("dashboard.giveaways.dialog.who.minStandingLevel")
      }}</FieldLabel>
      <OptionSelect
        id="giveaway-min-standing"
        v-model="form.minStandingLevel"
        data-giveaway-min-standing
        :options="standingChoices"
      />
    </Field>
    <div class="grid grid-cols-2 gap-3">
      <Field v-for="key in eligibilityFields" :key="key">
        <FieldLabel :for="`giveaway-${key}`">{{
          $t(`dashboard.giveaways.dialog.who.${key}`)
        }}</FieldLabel>
        <NumberInput
          :id="`giveaway-${key}`"
          v-model="form[key]"
          :data-giveaway-field="key"
          as-text
          optional
          :min="0"
        />
      </Field>
    </div>
  </FieldSet>

  <FieldSet class="gap-3">
    <div class="flex items-center gap-1.5">
      <FieldLegend variant="label" class="mb-0">{{
        $t("dashboard.giveaways.dialog.tickets.legend")
      }}</FieldLegend>
      <FieldInfo>{{ $t("dashboard.giveaways.dialog.tickets.help") }}</FieldInfo>
    </div>
    <div class="grid grid-cols-2 gap-3 sm:grid-cols-4">
      <Field v-for="key in ticketFields" :key="key">
        <FieldLabel :for="`giveaway-${key}`">{{
          $t(`dashboard.giveaways.dialog.tickets.${key}`)
        }}</FieldLabel>
        <NumberInput
          :id="`giveaway-${key}`"
          v-model="form[key]"
          :data-giveaway-field="key"
          as-text
          :min="1"
        />
      </Field>
    </div>
  </FieldSet>

  <FieldSet class="gap-3">
    <FieldLegend variant="label">{{ $t("dashboard.giveaways.dialog.draw.legend") }}</FieldLegend>
    <div class="grid grid-cols-2 gap-3">
      <Field>
        <FieldLabel for="giveaway-winners">{{ $t("dashboard.giveaways.dialog.winners") }}</FieldLabel>
        <NumberInput
          id="giveaway-winners"
          v-model="form.winnerCount"
          data-giveaway-winners
          as-text
          :min="1"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="giveaway-claim-window">{{
            $t("dashboard.giveaways.dialog.draw.claimWindow")
          }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.giveaways.dialog.draw.claimWindowHelp") }}</FieldInfo>
        </div>
        <NumberInput
          id="giveaway-claim-window"
          v-model="form.claimWindowMinutes"
          data-giveaway-claim-window
          as-text
          optional
          :min="1"
        />
      </Field>
    </div>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="giveaway-close-at">{{
          $t("dashboard.giveaways.dialog.draw.closeAt")
        }}</FieldLabel>
        <FieldInfo>{{ $t("dashboard.giveaways.dialog.draw.closeAtHelp") }}</FieldInfo>
      </div>
      <Input
        id="giveaway-close-at"
        v-model="form.scheduledCloseAt"
        data-giveaway-close-at
        type="datetime-local"
      />
    </Field>
  </FieldSet>

  <FieldSet class="gap-3">
    <FieldLegend variant="label">{{ $t("dashboard.giveaways.dialog.prize.legend") }}</FieldLegend>
    <Field>
      <FieldLabel for="giveaway-prize-mode">{{
        $t("dashboard.giveaways.dialog.prize.mode")
      }}</FieldLabel>
      <Select v-model="form.prizeMode">
        <SelectTrigger id="giveaway-prize-mode" data-giveaway-prize-mode class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="mode in shownPrizeModes" :key="mode" :value="mode">
            {{ $t(`dashboard.giveaways.dialog.prize.modes.${mode}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <template v-if="form.prizeMode === 'currency'">
      <Field v-if="!form.prizeFromPot">
        <FieldLabel for="giveaway-prize-amount">{{
          $t("dashboard.giveaways.dialog.prize.amount")
        }}</FieldLabel>
        <NumberInput
          id="giveaway-prize-amount"
          v-model="form.prizeCurrencyAmount"
          data-giveaway-prize-amount
          as-text
          :min="1"
        />
      </Field>
      <LabeledSwitch
        v-if="can('giveaways:write')"
        v-model="form.prizeFromPot"
        waits
        data-giveaway-prize-from-pot
        :label="$t('dashboard.giveaways.dialog.prize.fromPot')"
        :help="$t('dashboard.giveaways.dialog.prize.fromPotHelp')"
      />
    </template>
    <Field v-else-if="form.prizeMode === 'pipeline'">
      <FieldLabel for="giveaway-prize-pipeline">{{
        $t("dashboard.giveaways.dialog.prize.pipeline")
      }}</FieldLabel>
      <TargetPicker
        v-model:target="form.prizeTarget"
        data-giveaway-prize-pipeline
        trigger-id="giveaway-prize-pipeline"
        :kinds="['command', 'pipeline', 'action']"
        :label="$t('dashboard.giveaways.dialog.prize.pipeline')"
      />
    </Field>
    <Field v-else-if="form.prizeMode === 'code_pool'">
      <FieldLabel for="giveaway-prize-pool">{{
        $t("dashboard.giveaways.dialog.prize.pool")
      }}</FieldLabel>
      <Select v-model="form.prizeCodePoolId">
        <SelectTrigger id="giveaway-prize-pool" data-giveaway-prize-pool class="w-full">
          <SelectValue :placeholder="$t('dashboard.giveaways.dialog.prize.poolPlaceholder')" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="pool in pools.data.value ?? []" :key="pool.id" :value="pool.id">
            {{ pool.name }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
  </FieldSet>
</template>
