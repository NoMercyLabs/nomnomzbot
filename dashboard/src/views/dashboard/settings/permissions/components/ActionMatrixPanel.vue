<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who may do what in one area: each action of the area with the lowest role that may do it in this channel.
// A protected action cannot go below its floor; the bot clamps it and the choices below the floor are off.
import Reset from '~icons/nnz/arrow-counter-clockwise';
import Locked from '~icons/nnz/locked';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  rungOf,
  rungs,
  useActionMatrix,
  useResetActionLevel,
  useSetActionLevel,
  type ActionPermission,
  type RungName,
} from '@/api/permissions';
import DetailClose from '@/components/layout/DetailClose.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import { areaOf, matchesSearch, useActionAbout, useActionName, useAreaLabel } from '../actionArea';
import OptionSelect, { type Option } from './OptionSelect.vue';

// area: the one area this panel shows (the first part of the action key); search narrows it further.
const props = defineProps<{
  canManage: boolean;
  area: string;
  search: string;
}>();

// The search box belongs to the page, so the page takes the search away.
defineEmits<{ clearSearch: [] }>();

const { t } = useI18n();
const labelOf = useAreaLabel();
const nameOf = useActionName();
const aboutOf = useActionAbout();
const { channelId } = useCurrentChannel();
const matrix = useActionMatrix(channelId);
const setLevel = useSetActionLevel(channelId);
const reset = useResetActionLevel(channelId);
const state = usePanelState(matrix, (rows) =>
  rows.length === 0);
const error = ref<string | undefined>(undefined);

const planes = ['Community', 'Management'] as const;

const shown = computed(() =>
  (matrix.data.value ?? []).filter((row) =>
    areaOf(row.actionKey) === props.area && matchesSearch(row, props.search, nameOf, aboutOf)));

// What the action allows sits under the name, unless the name already is that sentence.
const named = (row: ActionPermission) => {
  const name = nameOf(row);
  const about = aboutOf(row);

  return {
    row,
    name,
    detail: about === name
      ? undefined
      : about,
  };
};

const byPlane = computed(() =>
  planes
    .map((plane) => ({
      plane,
      rows: shown.value.filter((row) => Number(row.plane) === planes.indexOf(plane)).map(named),
    }))
    .filter((group) => group.rows.length > 0));

const rungLabel = (name: string): string => t(`dashboard.settings.permissions.role.${name}`);

function optionsFor(row: ActionPermission): Option[] {
  return rungs.map((rung) => ({
    value: rung.name,
    label: rungLabel(rung.name),
    disabled: rung.level < Number(row.floorLevel),
  }));
}

// The bot's danger tiers are Critical (0), Tos (1) and Low (2); only Low may be freely lowered.
const lowTier = 2;
const isProtected = (row: ActionPermission): boolean => Number(row.floorTier) !== lowTier;

async function run(action: Promise<void>): Promise<void> {
  error.value = undefined;

  try {
    await action;
  } catch (failure) {
    error.value = errorText(failure, t);
  }
}

const changeLevel = (actionKey: string, rung: RungName): Promise<void> =>
  run(setLevel.mutateAsync({ actionKey, rung }));
</script>

<template>
  <PanelCard
    data-panel="action-matrix"
    :title="labelOf(area)"
    :description="$t('dashboard.settings.permissions.matrix.description')"
    :state="state"
    :empty-text="$t('dashboard.settings.permissions.matrix.empty')"
    :error-text="$t('dashboard.settings.permissions.matrix.loadFailed')"
    :error="matrix.error.value"
    @retry="matrix.refetch()"
  >
    <template #actions>
      <DetailClose />
    </template>
    <EmptyState
      v-if="byPlane.length === 0"
      :kind="search.trim() === '' ? 'none' : 'noMatch'"
      :query="search.trim()"
      :description="search.trim() === '' ? $t('dashboard.settings.permissions.matrix.empty') : undefined"
      :clearable="search.trim() !== ''"
      @clear="$emit('clearSearch')"
    />
    <section v-for="group in byPlane" :key="group.plane" class="pb-3">
      <h3 class="px-2 pb-1 text-sm font-medium text-muted-foreground">
        {{ $t(`dashboard.settings.permissions.matrix.plane.${group.plane}`) }}
      </h3>
      <RowGroup>
        <div
          v-for="{ row, name, detail } in group.rows"
          :key="row.actionKey"
          :data-action="row.actionKey"
        >
          <SummaryRow stack :title="name" :detail="detail">
            <!-- The trailing part drops under the text on a phone, so the sentence keeps its width. -->
            <template #trailing>
              <Badge v-if="isProtected(row)" variant="outline" data-protected>
                <Locked class="size-4" />
                {{ $t('dashboard.settings.permissions.matrix.protected') }}
              </Badge>
              <!-- Before the picker, so every picker ends at the row's edge and stands in one column. -->
              <Button
                v-if="row.overrideLevel != null && canManage"
                variant="ghost"
                size="icon"
                data-action-reset
                :aria-label="$t('dashboard.settings.permissions.matrix.reset', { action: name })"
                :loading="reset.isPending.value && reset.variables.value === row.actionKey"
                :disabled="reset.isPending.value"
                @click="run(reset.mutateAsync(row.actionKey))"
              >
                <Reset class="size-5" />
              </Button>
              <OptionSelect
                data-action-level
                :label="$t('dashboard.settings.permissions.matrix.levelOf', { action: name })"
                :model-value="rungOf(row.effectiveLevel)"
                :options="optionsFor(row)"
                :disabled="!canManage"
                @update:model-value="changeLevel(row.actionKey, $event as RungName)"
              />
            </template>
          </SummaryRow>
        </div>
      </RowGroup>
    </section>
    <InlineNotice v-if="error" tone="error" compact class="pt-3">{{ error }}</InlineNotice>
  </PanelCard>
</template>
