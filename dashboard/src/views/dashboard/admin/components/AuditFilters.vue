<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The audit search filters: permission, outcome, who, which tenant and a day range. All optional.
import type { AcceptableValue } from 'reka-ui';
import { computed, ref } from 'vue';

import PersonPicker from '@/components/layout/PersonPicker.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { personOn, type PersonChoice } from '@/lib/person';
import ChevronDown from '~icons/nnz/chevron-down';

import AdminChannelPicker from './AdminChannelPicker.vue';
import { useTenantSearch } from './tenantSearch';

export type AuditFilterValues = {
  permission: string;
  outcome: string;
  principalId: string;
  targetBroadcasterId: string;
  from: string;
  to: string;
};

// The select cannot hold an empty value, so "any outcome" travels as this word and is stored as empty.
const ANY: string = 'any';

const filters = defineModel<AuditFilterValues>({ required: true });

// Below md the six fields fold behind one toggle; the badge says how many are set.
const setCount = computed<number>(
  () => Object.values(filters.value).filter((value) => value !== '').length,
);

// The operator and the channel are found by name; the filter keeps the id of the pick, the field shows the name.
const operator = ref<PersonChoice | null>(null);
const channel = ref<PersonChoice | null>(null);

// The operator is any person who joined, so this search names no kind.
const operators = useTenantSearch({}, (person) => [{
  ...personOn(person.platforms[0], person.userId),
  label: person.displayName,
  subLabel: person.login,
}]);
const operatorSearch = operators.search;

function pickOperator(person: PersonChoice | null): void {
  operator.value = person;
  change('principalId', person?.id ?? '');
}

function pickChannel(picked: PersonChoice | null): void {
  channel.value = picked;
  change('targetBroadcasterId', picked?.id ?? '');
}

function change(key: keyof AuditFilterValues, value: string | number): void {
  filters.value = { ...filters.value, [key]: String(value) };
}

function changeOutcome(value: AcceptableValue): void {
  change('outcome', value === ANY
    ? ''
    : String(value));
}
</script>

<template>
  <Collapsible data-page-inset class="flex flex-col gap-3">
    <CollapsibleTrigger as-child>
      <Button variant="outline" data-filters-toggle class="w-full justify-between md:hidden">
        <span class="flex items-center gap-2">
          {{ $t("dashboard.admin.audit.filters.toggle") }}
          <Badge v-if="setCount > 0" variant="secondary" data-filters-count>{{ setCount }}</Badge>
        </span>
        <ChevronDown class="size-5 transition-transform in-data-[state=open]:rotate-180" />
      </Button>
    </CollapsibleTrigger>
    <CollapsibleContent
      force-mount
      class="grid grid-cols-2 gap-3 max-md:data-[state=closed]:hidden xl:grid-cols-6"
      data-audit-filters
    >
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.permission") }}</FieldLabel>
        <Input
          :model-value="filters.permission"
          :placeholder="$t('dashboard.admin.audit.filters.permissionHint')"
          @update:model-value="change('permission', $event)"
        />
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.outcome") }}</FieldLabel>
        <Select :model-value="filters.outcome === '' ? ANY : filters.outcome" @update:model-value="changeOutcome">
          <SelectTrigger :aria-label="$t('dashboard.admin.audit.filters.outcome')" class="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem :value="ANY">{{ $t("dashboard.admin.audit.outcome.any") }}</SelectItem>
            <SelectItem value="Allowed">{{ $t("dashboard.admin.audit.outcome.Allowed") }}</SelectItem>
            <SelectItem value="Denied">{{ $t("dashboard.admin.audit.outcome.Denied") }}</SelectItem>
          </SelectContent>
        </Select>
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.principal") }}</FieldLabel>
        <PersonPicker
          v-model:search="operatorSearch"
          :picked="filters.principalId === '' ? null : operator"
          :people="operators.people.value"
          :state="operators.state.value"
          :error="operators.error.value"
          :label="$t('dashboard.admin.audit.filters.principal')"
          @pick="pickOperator"
          @retry="operators.retry"
        />
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.tenant") }}</FieldLabel>
        <AdminChannelPicker
          page="audit-log"
          :picked="filters.targetBroadcasterId === '' ? null : channel"
          :label="$t('dashboard.admin.audit.filters.tenant')"
          @pick="pickChannel"
        />
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.from") }}</FieldLabel>
        <Input type="date" :model-value="filters.from" @update:model-value="change('from', $event)" />
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.admin.audit.filters.to") }}</FieldLabel>
        <Input type="date" :model-value="filters.to" @update:model-value="change('to', $event)" />
      </Field>
    </CollapsibleContent>
  </Collapsible>
</template>
