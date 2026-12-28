<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of one chat filter. What it checks picks which fields show.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { CHAT_FILTER_ACTIONS, CHAT_FILTER_TYPES } from '@/api/chatFilters';
import NumberRow from '@/components/layout/NumberRow.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import TargetPicker from '@/components/layout/TargetPicker.vue';
import { Field, FieldError, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';

import {
  exemptRungs,
  problems,
  type ChatFilterDraft,
  type ChatFilterProblem,
} from '../chatFilterDraft';

// marked: a field that stops the save says why. A new filter starts unmarked, so it does not open in red.
// saved: the bot holds this filter already. It keeps its type, so the type can only be picked for a new one.
const props = defineProps<{ marked: boolean; saved?: boolean }>();

const draft = defineModel<ChatFilterDraft>('draft', { required: true });

const { t } = useI18n();
const base = useId();

const shown = computed<ChatFilterProblem[]>(() =>
  props.marked
    ? problems(draft.value)
    : []);

const choose = (group: string, values: readonly string[]): Choice[] =>
  values.map((value) => ({ value, label: t(`dashboard.settings.chatFilters.${group}.${value}`) }));

const typeChoices = computed<Choice[]>(() => choose('types', CHAT_FILTER_TYPES));
const actionChoices = computed<Choice[]>(() => choose('actions', CHAT_FILTER_ACTIONS));
const roleChoices = computed<Choice[]>(() => choose('roles', exemptRungs(draft.value.exemptRung)));
</script>

<template>
  <Field :data-invalid="shown.includes('name') ? true : undefined">
    <FieldLabel :for="`${base}-name`">{{ $t('dashboard.settings.chatFilters.fields.name') }}</FieldLabel>
    <Input :id="`${base}-name`" v-model="draft.name" data-field="name" />
    <FieldError v-if="shown.includes('name')">
      {{ $t('dashboard.settings.chatFilters.problems.name') }}
    </FieldError>
  </Field>

  <Field>
    <div class="flex items-center gap-1.5">
      <FieldLabel>{{ $t('dashboard.settings.chatFilters.fields.type') }}</FieldLabel>
      <FieldInfo v-if="saved">{{ $t('dashboard.settings.chatFilters.fields.typeLocked') }}</FieldInfo>
    </div>
    <OptionSelect
      v-model="draft.filterType"
      data-field="filterType"
      :options="typeChoices"
      :disabled="saved"
      :aria-label="$t('dashboard.settings.chatFilters.fields.type')"
    />
  </Field>

  <Field v-if="draft.filterType === 'Regex'" :data-invalid="shown.includes('pattern') ? true : undefined">
    <FieldLabel :for="`${base}-pattern`">
      {{ $t('dashboard.settings.chatFilters.fields.pattern') }}
    </FieldLabel>
    <Input :id="`${base}-pattern`" v-model="draft.pattern" data-field="pattern" class="font-mono" />
    <FieldError v-if="shown.includes('pattern')">
      {{ $t('dashboard.settings.chatFilters.problems.pattern') }}
    </FieldError>
  </Field>

  <Field v-if="draft.filterType === 'Blocklist'" :data-invalid="shown.includes('terms') ? true : undefined">
    <FieldLabel :for="`${base}-terms`">{{ $t('dashboard.settings.chatFilters.fields.terms') }}</FieldLabel>
    <Textarea :id="`${base}-terms`" v-model="draft.terms" data-field="terms" rows="4" />
    <FieldError v-if="shown.includes('terms')">
      {{ $t('dashboard.settings.chatFilters.problems.terms') }}
    </FieldError>
  </Field>

  <template v-if="draft.filterType === 'LinkPolicy'">
    <Field>
      <FieldLabel :for="`${base}-domains`">
        {{ $t('dashboard.settings.chatFilters.fields.allowedDomains') }}
      </FieldLabel>
      <Textarea
        :id="`${base}-domains`"
        v-model="draft.allowedDomains"
        data-field="allowedDomains"
        rows="3"
      />
    </Field>
    <RowGroup>
      <SettingRow
        v-model="draft.matchBareDomains"
        waits
        data-field="matchBareDomains"
        :title="$t('dashboard.settings.chatFilters.fields.bareDomains')"
        :description="$t('dashboard.settings.chatFilters.fields.bareDomainsHelp')"
      />
    </RowGroup>
  </template>

  <Field>
    <FieldLabel>{{ $t('dashboard.settings.chatFilters.fields.action') }}</FieldLabel>
    <OptionSelect
      v-model="draft.action"
      data-field="action"
      :options="actionChoices"
      :aria-label="$t('dashboard.settings.chatFilters.fields.action')"
    />
  </Field>

  <RowGroup v-if="draft.action === 'Timeout'">
    <NumberRow
      v-model="draft.timeoutSeconds"
      data-field="timeoutSeconds"
      :title="$t('dashboard.settings.chatFilters.fields.timeout')"
      :description="$t('dashboard.settings.chatFilters.fields.timeoutHelp')"
      :min="1"
      :error="shown.includes('timeout') ? $t('dashboard.settings.chatFilters.problems.timeout') : undefined"
    />
  </RowGroup>

  <Field>
    <div class="flex items-center gap-1.5">
      <FieldLabel>{{ $t('dashboard.settings.chatFilters.fields.target') }}</FieldLabel>
      <FieldInfo>{{ $t('dashboard.settings.chatFilters.fields.targetHelp') }}</FieldInfo>
    </div>
    <TargetPicker
      v-model:target="draft.target"
      clearable
      data-field="target"
      :kinds="['command', 'pipeline', 'action']"
      :label="$t('dashboard.settings.chatFilters.fields.target')"
    />
  </Field>

  <Field>
    <FieldLabel>{{ $t('dashboard.settings.chatFilters.fields.exempt') }}</FieldLabel>
    <OptionSelect
      v-model="draft.exemptRung"
      data-field="exemptRung"
      :options="roleChoices"
      :aria-label="$t('dashboard.settings.chatFilters.fields.exempt')"
    />
  </Field>

  <RowGroup>
    <SettingRow
      v-model="draft.isCaseSensitive"
      waits
      data-field="isCaseSensitive"
      :title="$t('dashboard.settings.chatFilters.fields.caseSensitive')"
    />
  </RowGroup>
</template>
