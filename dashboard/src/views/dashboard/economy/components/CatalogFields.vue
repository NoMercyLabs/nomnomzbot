<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a store item: what it is called, what it costs, what it runs, and the limits on buying it.
import { useId } from 'vue';

import { rungNames } from '@/api/permissions';
import SettingRow from '@/components/layout/SettingRow.vue';
import TargetPicker from '@/components/layout/TargetPicker.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';

import type { CatalogForm } from '../economyForms';

// The effect kind is chosen when the item is made; the bot does not let it change afterwards.
withDefaults(defineProps<{ kindLocked?: boolean; readonly?: boolean }>(), {
  kindLocked: false,
  readonly: false,
});

const form = defineModel<CatalogForm>('form', { required: true });
const id = useId();
</script>

<template>
  <Field>
    <FieldLabel :for="`${id}-name`">{{ $t('dashboard.economy.catalog.dialog.name') }}</FieldLabel>
    <Input
      :id="`${id}-name`"
      v-model="form.name"
      autocomplete="off"
      :aria-label="$t('dashboard.economy.catalog.dialog.name')"
    />
  </Field>
  <Field>
    <FieldLabel :for="`${id}-about`">{{ $t('dashboard.economy.catalog.dialog.about') }}</FieldLabel>
    <Input
      :id="`${id}-about`"
      v-model="form.description"
      autocomplete="off"
      :aria-label="$t('dashboard.economy.catalog.dialog.about')"
    />
  </Field>
  <div class="grid gap-4 sm:grid-cols-2">
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${id}-sink`">{{ $t('dashboard.economy.catalog.dialog.sink') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.catalog.dialog.sinkHelp') }}</FieldInfo>
      </div>
      <Input
        :id="`${id}-sink`"
        v-model="form.sinkType"
        autocomplete="off"
        :disabled="kindLocked"
        :aria-label="$t('dashboard.economy.catalog.dialog.sink')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-cost`">{{ $t('dashboard.economy.catalog.dialog.cost') }}</FieldLabel>
      <Input
        :id="`${id}-cost`"
        v-model.number="form.cost"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.catalog.dialog.cost')"
      />
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.catalog.dialog.permission') }}</FieldLabel>
      <Select v-model="form.permission">
        <SelectTrigger :aria-label="$t('dashboard.economy.catalog.dialog.permission')" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="level in rungNames" :key="level" :value="level">
            {{ level }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.catalog.dialog.pipeline') }}</FieldLabel>
      <TargetPicker
        v-model:target="form.target"
        clearable
        :disabled="readonly"
        :kinds="['command', 'pipeline', 'action']"
        :label="$t('dashboard.economy.catalog.dialog.pipeline')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-cooldown`">{{ $t('dashboard.economy.catalog.dialog.cooldown') }}</FieldLabel>
      <Input
        :id="`${id}-cooldown`"
        v-model.number="form.cooldown"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.catalog.dialog.cooldown')"
      />
    </Field>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${id}-stock`">{{ $t('dashboard.economy.catalog.dialog.stock') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.catalog.dialog.stockHelp') }}</FieldInfo>
      </div>
      <Input
        :id="`${id}-stock`"
        v-model.number="form.stockLimit"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.catalog.dialog.stock')"
      />
    </Field>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${id}-per-stream`">{{ $t('dashboard.economy.catalog.dialog.perStream') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.catalog.dialog.perStreamHelp') }}</FieldInfo>
      </div>
      <Input
        :id="`${id}-per-stream`"
        v-model.number="form.perStream"
        type="number"
        min="0"
        step="1"
        :aria-label="$t('dashboard.economy.catalog.dialog.perStream')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-order`">{{ $t('dashboard.economy.catalog.dialog.order') }}</FieldLabel>
      <Input
        :id="`${id}-order`"
        v-model.number="form.sortOrder"
        type="number"
        step="1"
        :aria-label="$t('dashboard.economy.catalog.dialog.order')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-icon`">{{ $t('dashboard.economy.catalog.dialog.icon') }}</FieldLabel>
      <Input
        :id="`${id}-icon`"
        v-model="form.iconUrl"
        type="url"
        autocomplete="off"
        :aria-label="$t('dashboard.economy.catalog.dialog.icon')"
      />
    </Field>
  </div>
  <SettingRow
    v-model="form.cooldownPerUser"
    :readonly="readonly"
    :title="$t('dashboard.economy.catalog.dialog.perUser')"
    :description="$t('dashboard.economy.catalog.dialog.perUserHelp')"
  />
</template>
