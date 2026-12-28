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
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { rungNames } from '@/api/permissions';
import { storeEffectKinds } from '@/api/vocabulary';
import AssetPicker from '@/components/layout/AssetPicker.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { withStoredChoice } from '@/components/layout/storedChoice';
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
const { t } = useI18n();

const effectChoices = computed(() => {
  const listed = storeEffectKinds.map((kind) => ({
    value: kind,
    label: t(`dashboard.economy.catalog.dialog.sinks.${kind}`),
  }));

  return withStoredChoice(listed, form.value.sinkType);
});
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
      <OptionSelect
        :id="`${id}-sink`"
        v-model="form.sinkType"
        data-catalog-effect
        :options="effectChoices"
        :placeholder="$t('dashboard.economy.catalog.dialog.sinkPlaceholder')"
        :disabled="kindLocked"
        :aria-label="$t('dashboard.economy.catalog.dialog.sink')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-cost`">{{ $t('dashboard.economy.catalog.dialog.cost') }}</FieldLabel>
      <NumberInput
        :id="`${id}-cost`"
        v-model="form.cost"
        :min="0"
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
      <NumberInput
        :id="`${id}-cooldown`"
        v-model="form.cooldown"
        :min="0"
        :aria-label="$t('dashboard.economy.catalog.dialog.cooldown')"
      />
    </Field>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${id}-stock`">{{ $t('dashboard.economy.catalog.dialog.stock') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.catalog.dialog.stockHelp') }}</FieldInfo>
      </div>
      <NumberInput
        :id="`${id}-stock`"
        v-model="form.stockLimit"
        optional
        :min="0"
        :aria-label="$t('dashboard.economy.catalog.dialog.stock')"
      />
    </Field>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${id}-per-stream`">{{ $t('dashboard.economy.catalog.dialog.perStream') }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.catalog.dialog.perStreamHelp') }}</FieldInfo>
      </div>
      <NumberInput
        :id="`${id}-per-stream`"
        v-model="form.perStream"
        optional
        :min="0"
        :aria-label="$t('dashboard.economy.catalog.dialog.perStream')"
      />
    </Field>
    <Field>
      <FieldLabel :for="`${id}-order`">{{ $t('dashboard.economy.catalog.dialog.order') }}</FieldLabel>
      <NumberInput
        :id="`${id}-order`"
        v-model="form.sortOrder"
        :aria-label="$t('dashboard.economy.catalog.dialog.order')"
      />
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.catalog.dialog.icon') }}</FieldLabel>
      <AssetPicker
        kind="image"
        :value="form.iconUrl"
        :label="$t('dashboard.economy.catalog.dialog.icon')"
        @update="form.iconUrl = $event"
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
