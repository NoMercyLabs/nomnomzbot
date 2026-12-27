<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's own commands: one row per command that matches the search, in the page's sort. The open
// command is the `selected` name. The bot's system commands live on their own tab, never in this list; a
// channel command that repeats one is marked, and one confirmed action moves every copy out to system.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  triggerWord,
  useBuiltins,
  useCommands,
  useDeleteCommand,
  useToggleCommand,
  type CommandListItem,
} from '@/api/commands';
import { Switch } from '@/components/ui/switch';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import SearchField from '@/components/layout/SearchField.vue';
import ListSort from '@/components/layout/ListSort.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { errorToast } from '@/composables/useActionToast';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useCan } from '@/composables/useCan';
import { useScreenFrom } from '@/composables/useLayout';
import type { ListSort as ListSortOf } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import CommandStarterCards from './CommandStarterCards.vue';

export type CommandSort = 'uses' | 'name';

// From the tablet width the sort sits in the page control bar and the search in the panel header, so the list
// panel lines up with the detail panel. On a phone the panel has no header: the sort and the search share one row.
const props = defineProps<{
  selected: string | null;
  sort: ListSortOf<CommandSort>;
  sortOptions: readonly { value: CommandSort; label: string }[];
}>();

const { key: sortKey, direction: sortDirection, flip: flipSort, sorted } = props.sort;
const emit = defineEmits<{
  pick: [name: string];
  create: [];
}>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const commands = useCommands(channelId);
const builtins = useBuiltins(channelId);
const toggleCommand = useToggleCommand(channelId);

const tablet = useScreenFrom('tablet');
const search = ref('');

const panel = usePanelState(commands, (data: CommandListItem[]): boolean =>
  data.length === 0);

function matches(row: CommandListItem, needle: string): boolean {
  return [row.name, ...row.aliases].some((word): boolean => word.toLowerCase().includes(needle));
}

const needle = computed<string>(() => search.value.trim().replace(/^!+/, '').toLowerCase());

// The system command words, so a channel command named like one (or with one as an alias) is found.
const systemWords = computed<Set<string>>(
  () =>
    new Set((builtins.data.value ?? []).map((row): string => triggerWord(row).toLowerCase())),
);

function systemTwin(row: CommandListItem): string | undefined {
  return [row.name, ...row.aliases].find((word): boolean =>
    systemWords.value.has(word.toLowerCase()));
}

const all = computed<CommandListItem[]>(() => commands.data.value ?? []);
const copies = computed<CommandListItem[]>(() =>
  all.value.filter((row): boolean => systemTwin(row) !== undefined));
const duplicates = computed<number>(() => copies.value.length);

// The system command already answers to the copy's word, so moving a copy to system removes the channel copy.
const removeCommand = useDeleteCommand(channelId);
const moveOpen = ref(false);
const moveNames = computed<string>(() =>
  copies.value.map((row): string => `!${row.name}`).join(', '));

const moving = ref(false);
const moveFailure = ref<string | undefined>(undefined);

watch(moveOpen, (): void => {
  moveFailure.value = undefined;
});

// A refused delete never stops the rest: every copy is tried, and the ones that stayed are named.
async function moveCopies(): Promise<void> {
  const names = copies.value.map((row): string => row.name);
  const left: string[] = [];
  let reason = '';

  moveFailure.value = undefined;
  moving.value = true;

  for (const commandName of names) {
    try {
      await removeCommand.mutateAsync({ commandName });
    } catch (failure) {
      left.push(`!${commandName}`);
      reason = errorText(failure, t);
    }
  }

  moving.value = false;

  if (left.length === 0) {
    moveOpen.value = false;

    return;
  }

  const message = t('dashboard.commands.list.moveLeft', {
    count: left.length,
    total: names.length,
    names: left.join(', '),
    reason,
  });

  // Closed while the deletes ran: the message still has to reach the streamer.
  if (moveOpen.value) {
    moveFailure.value = message;
  } else {
    errorToast({ what: message });
  }
}

function sortValue(row: CommandListItem, key: CommandSort): number | string {
  return key === 'name'
    ? row.name
    : Number(row.useCount);
}

const matching = computed<CommandListItem[]>(() =>
  all.value.filter((row): boolean => matches(row, needle.value)));
const rows = computed<CommandListItem[]>(() => sorted(matching.value, sortValue));

function toggle(commandName: string, isEnabled: boolean): void {
  toggleCommand.mutate({ commandName, isEnabled });
}

// The row names what kind of command it is; the reply text itself lives in the editor (owner 2026-10-13).
function kindOf(row: CommandListItem): string {
  if (row.tier === 'pipeline')
    return t('dashboard.commands.list.kindPipeline');

  if (row.tier === 'code')
    return t('dashboard.commands.list.kindCode');

  if ((row.templateResponses?.length ?? 0) > 0)
    return t('dashboard.commands.list.kindRandom');

  return t('dashboard.commands.list.kindText');
}

function detailOf(row: CommandListItem): string {
  const uses = Number(row.useCount);

  return `${kindOf(row)} · ${t('dashboard.commands.list.uses', { count: uses })}`;
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col gap-3">
    <div v-if="!tablet" data-command-controls class="flex items-center gap-2 px-4">
      <SearchField
        v-model="search"
        class="min-w-0 flex-1"
        :placeholder="$t('dashboard.commands.list.search')"
      />
      <ListSort
        v-model="sortKey"
        :direction="sortDirection"
        :label="$t('dashboard.commands.list.sort')"
        :options="sortOptions"
        @flip="flipSort"
      />
    </div>
    <ListPanel
      v-model="search"
      :title="$t('dashboard.commands.list.title')"
      :placeholder="$t('dashboard.commands.list.search')"
      :count="$t('dashboard.commands.list.count', { count: rows.length })"
      :headless="!tablet"
      :state="panel"
      :error-text="$t('dashboard.commands.list.error')"
      :error="commands.error.value"
      @retry="commands.refetch()"
    >
      <template #empty>
        <EmptyState kind="none" :description="$t('dashboard.commands.list.empty')">
          <template v-if="can('commands:write')" #action>
            <Button type="button" size="sm" variant="outline" @click="emit('create')">{{
              $t("dashboard.commands.list.makeFirst")
            }}</Button>
          </template>
        </EmptyState>
        <CommandStarterCards v-if="can('commands:write')" @created="emit('pick', $event)" />
      </template>
      <div
        v-if="duplicates > 0"
        class="flex flex-col items-start gap-2 px-4 py-2"
      >
        <p data-system-duplicates class="text-sm text-muted-foreground">
          {{ $t("dashboard.commands.list.duplicates", { count: duplicates, total: all.length }) }}
        </p>
        <Button
          v-if="can('commands:write')"
          type="button"
          size="sm"
          variant="outline"
          :disabled="removeCommand.isPending.value"
          @click="moveOpen = true"
        >
          {{ $t("dashboard.commands.list.moveCopies") }}
        </Button>
      </div>
      <EmptyState
        v-if="rows.length === 0"
        kind="noMatch"
        :description="$t('dashboard.commands.list.noMatch')"
      >
        <template v-if="can('commands:write')" #action>
          <Button
            data-create-from-search
            type="button"
            size="sm"
            variant="outline"
            @click="emit('create')"
          >{{ $t("dashboard.commands.list.createFromSearch") }}</Button>
        </template>
      </EmptyState>
      <SummaryRow
        v-for="row in rows"
        :key="row.id"
        pick
        :selected="row.name === selected"
        :title="`!${row.name}`"
        :detail="detailOf(row)"
        data-command-row
        :data-command-name="row.name"
        @click="emit('pick', row.name)"
      >
        <!-- From the tablet width the chips sit beside the switch; on a phone they sit under the name, so
               the switch column keeps one x position on every row. -->
        <template v-if="tablet && (!row.isEnabled || systemTwin(row))" #end>
          <StatusBadge
            v-if="systemTwin(row)"
            data-system-duplicate
            tone="off"
            :label="$t('dashboard.commands.list.repeats', { name: `!${systemTwin(row)}` })"
          />
          <StatusBadge v-if="!row.isEnabled" tone="off" :label="$t('dashboard.commands.list.off')" />
        </template>
        <template v-if="!tablet && (!row.isEnabled || systemTwin(row))" #meta>
          <span class="flex flex-wrap items-center gap-x-3 gap-y-1">
            <StatusBadge
              v-if="systemTwin(row)"
              data-system-duplicate
              tone="off"
              :label="$t('dashboard.commands.list.repeats', { name: `!${systemTwin(row)}` })"
            />
            <StatusBadge v-if="!row.isEnabled" tone="off" :label="$t('dashboard.commands.list.off')" />
          </span>
        </template>
        <template v-if="can('commands:write')" #trailing>
          <Switch
            :model-value="row.isEnabled"
            :aria-label="`!${row.name}`"
            @update:model-value="toggle(row.name, $event)"
          />
        </template>
      </SummaryRow>
    </ListPanel>
    <ConfirmDialog
      v-model:open="moveOpen"
      :title="$t('dashboard.commands.list.moveTitle', { count: duplicates })"
      :description="$t('dashboard.commands.list.moveBody', { names: moveNames })"
      :action="$t('dashboard.commands.list.moveAction')"
      :pending="moving"
      :error="moveFailure"
      @confirm="moveCopies"
    />
  </div>
</template>
