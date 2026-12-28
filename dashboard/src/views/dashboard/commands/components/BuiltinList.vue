<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The commands the bot ships with. A row opens the command's editor; the switch beside it turns the
// command on or off; a system command that is always on has no switch. The row shows who may use it, its cooldowns and whether the channel changed them.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { triggerWord, useBuiltins, useToggleBuiltin, type BuiltinCommand } from '@/api/commands';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { byText } from '@/lib/order';
import { durationText, formatLength } from '@/lib/time';

defineProps<{ selected: string | null }>();
const emit = defineEmits<{ pick: [name: string] }>();

const { t, locale } = useI18n();
const { channelId } = useCurrentChannel();
const builtins = useBuiltins(channelId);
const toggle = useToggleBuiltin(channelId);

const search = ref('');
const needle = computed<string>(() => search.value.trim().replace(/^!+/, '').toLowerCase());

const rows = computed<BuiltinCommand[]>(() =>
  (builtins.data.value ?? [])
    .filter((row): boolean => triggerWord(row).toLowerCase().includes(needle.value))
    .sort(byText(triggerWord)),
);

type Settings = {
  role: string;
  cooldown: number;
  userCooldown: number;
};

// No cooldown reads "0 sec"; a run's length under a second would read "0 ms".
const wait = (seconds: number): string =>
  seconds === 0
    ? formatLength(seconds, locale.value)
    : durationText(seconds * 1000, locale.value);

const settingsLine = ({ role, cooldown, userCooldown }: Settings): string =>
  t('dashboard.commands.builtin.summary', {
    role: t(`dashboard.commands.builtin.roles.${role}`),
    cooldown: wait(cooldown),
    userCooldown: wait(userCooldown),
  });

const defaultsOf = (row: BuiltinCommand) =>
  ({
    role: row.defaultMinPermissionLevel,
    cooldown: Number(row.defaultCooldownSeconds),
    userCooldown: Number(row.defaultUserCooldownSeconds),
  }) as const satisfies Settings;

const effectiveOf = (row: BuiltinCommand) =>
  ({
    role: row.minPermissionLevelOverride ?? row.defaultMinPermissionLevel,
    cooldown: Number(row.cooldownSecondsOverride ?? row.defaultCooldownSeconds),
    userCooldown: Number(row.userCooldownSecondsOverride ?? row.defaultUserCooldownSeconds),
  }) as const satisfies Settings;

const isChanged = (row: BuiltinCommand): boolean =>
  row.minPermissionLevelOverride != null ||
  row.cooldownSecondsOverride != null ||
  row.userCooldownSecondsOverride != null;

function descriptionOf(row: BuiltinCommand): string {
  if (row.isReserved)
    return t('dashboard.commands.builtin.reserved');

  const settings = settingsLine(effectiveOf(row));

  return row.isAlwaysOn
    ? t('dashboard.commands.builtin.alwaysOn', { settings })
    : settings;
}

const hintOf = (row: BuiltinCommand): string =>
  isChanged(row)
    ? t('dashboard.commands.builtin.overrides', { value: settingsLine(defaultsOf(row)) })
    : t('dashboard.commands.builtin.usingDefault');

const state = usePanelState(builtins, (data: BuiltinCommand[]): boolean =>
  data.length === 0);
</script>

<template>
  <ListPanel
    v-model="search"
    :title="$t('dashboard.commands.builtin.title')"
    :placeholder="$t('dashboard.commands.list.search')"
    :count="$t('dashboard.commands.list.count', { count: rows.length })"
    :state="state"
    :row-count="rows.length"
    :empty-title="$t('dashboard.commands.builtin.emptyTitle')"
    :empty-text="$t('dashboard.commands.builtin.empty')"
    :error-text="$t('dashboard.commands.builtin.error')"
    :error="builtins.error.value"
    @retry="builtins.refetch()"
  >
    <SummaryRow
      v-for="row in rows"
      :key="row.builtinKey"
      pick
      chevron
      :selected="triggerWord(row) === selected"
      :title="`!${triggerWord(row)}`"
      :detail="descriptionOf(row)"
      :meta="hintOf(row)"
      data-builtin-row
      @click="emit('pick', triggerWord(row))"
    >
      <template v-if="!row.isAlwaysOn" #trailing>
        <GatedSwitch
          action="commands:write"
          :model-value="row.isEnabled"
          :aria-label="`!${triggerWord(row)}`"
          @update:model-value="toggle.mutate({ builtinKey: row.builtinKey, enabled: $event })"
        />
      </template>
    </SummaryRow>
  </ListPanel>
</template>
