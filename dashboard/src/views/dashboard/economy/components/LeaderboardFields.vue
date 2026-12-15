<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a leaderboard: what it ranks, over which set (the whole channel or one jar), for which period and
// how many places it shows.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSavingsJars } from '@/api/economy';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { sortedByText } from '@/lib/order';

import type { LeaderboardForm } from '../economyForms';

const metricKeys = ['balance', 'earned', 'spent'] as const;
const scopeKeys = ['channel', 'jar'] as const;
const periods = ['alltime', 'daily', 'weekly', 'monthly'] as const;

const form = defineModel<LeaderboardForm>('form', { required: true });
const id = useId();
const { t } = useI18n();

const metrics = computed<string[]>(() =>
  sortedByText(metricKeys, (item) =>
    t(`dashboard.economy.leaderboards.metrics.${item}`)));
const scopes = computed<string[]>(() =>
  sortedByText(scopeKeys, (item) =>
    t(`dashboard.economy.leaderboards.scopes.${item}`)));

const { channelId } = useCurrentChannel();
const jars = useSavingsJars(channelId);
const sortedJars = computed(() =>
  sortedByText(jars.data.value ?? [], (jar) =>
    jar.name));
</script>

<template>
  <div class="grid gap-4 sm:grid-cols-2">
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.leaderboards.dialog.metric') }}</FieldLabel>
      <Select v-model="form.metric">
        <SelectTrigger :aria-label="$t('dashboard.economy.leaderboards.dialog.metric')" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="item in metrics" :key="item" :value="item">
            {{ $t(`dashboard.economy.leaderboards.metrics.${item}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.leaderboards.dialog.period') }}</FieldLabel>
      <Select v-model="form.period">
        <SelectTrigger :aria-label="$t('dashboard.economy.leaderboards.dialog.period')" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <!-- list-order: periods run from all time down to the shortest span, as the board reads -->
          <SelectItem v-for="item in periods" :key="item" :value="item">
            {{ $t(`dashboard.economy.leaderboards.periods.${item}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.leaderboards.dialog.scope') }}</FieldLabel>
      <Select v-model="form.scope">
        <SelectTrigger :aria-label="$t('dashboard.economy.leaderboards.dialog.scope')" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="item in scopes" :key="item" :value="item">
            {{ $t(`dashboard.economy.leaderboards.scopes.${item}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field>
      <FieldLabel :for="`${id}-top`">{{ $t('dashboard.economy.leaderboards.dialog.topN') }}</FieldLabel>
      <Input
        :id="`${id}-top`"
        v-model.number="form.topN"
        type="number"
        min="1"
        max="100"
        step="1"
        :aria-label="$t('dashboard.economy.leaderboards.dialog.topN')"
      />
    </Field>
  </div>
  <Field v-if="form.scope === 'jar'">
    <FieldLabel>{{ $t('dashboard.economy.leaderboards.dialog.jar') }}</FieldLabel>
    <Select v-model="form.jarId">
      <SelectTrigger :aria-label="$t('dashboard.economy.leaderboards.dialog.jar')" class="w-full">
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <SelectItem v-for="item in sortedJars" :key="item.id" :value="item.id">
          {{ item.name }}
        </SelectItem>
      </SelectContent>
    </Select>
  </Field>
</template>
