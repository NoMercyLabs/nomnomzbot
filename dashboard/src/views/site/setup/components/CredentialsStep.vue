<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A step that asks for an app's client id and secret. The server names the fields; the page draws them.
import { reactive } from 'vue';

import { useSaveCredentials, useUseSharedTwitchApp, type SetupStep } from '@/api/setup';
import AppGuide from '@/components/layout/AppGuide.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Spinner } from '@/components/ui/spinner';

const props = defineProps<{ step: SetupStep }>();

const values = reactive<Record<string, string>>({});
const save = useSaveCredentials(() => props.step.key);
const useShared = useUseSharedTwitchApp();

const canSave = () =>
  props.step.fields.every((field) => !field.required || (values[field.key] ?? '').trim() !== '');
</script>

<template>
  <div class="flex flex-col gap-4">
    <AppGuide
      :provider="step.key === 'twitch_app' ? 'twitch' : step.key"
      :saved="step.complete"
      :admin="step.key === 'discord'"
    />

    <form class="flex flex-col gap-3" @submit.prevent="save.mutate({ ...values })">
      <Field v-for="field in step.fields" :key="field.key">
        <div class="flex items-center gap-1.5">
          <FieldLabel :for="`setup-${step.key}-${field.key}`">{{ field.label }}</FieldLabel>
          <FieldInfo v-if="field.help">{{ field.help }}</FieldInfo>
        </div>
        <Input
          :id="`setup-${step.key}-${field.key}`"
          v-model="values[field.key]"
          :type="field.type"
          autocomplete="off"
        />
      </Field>

      <div class="flex flex-wrap items-center gap-2">
        <Button
          type="submit"
          :variant="step.complete ? 'outline' : 'default'"
          :disabled="!canSave() || save.isPending.value"
        >
          <Spinner v-if="save.isPending.value" />
          {{ $t('site.setup.saveCredentials') }}
        </Button>
        <Button
          v-if="step.useSharedAction"
          type="button"
          variant="outline"
          :disabled="useShared.isPending.value"
          @click="useShared.mutate()"
        >
          <Spinner v-if="useShared.isPending.value" />
          {{ $t('site.setup.useShared') }}
        </Button>
      </div>
      <InlineNotice
        v-if="save.isError.value || useShared.isError.value"
        tone="error"
        :error="save.error.value ?? useShared.error.value"
        compact
      >
        {{ $t('site.setup.saveFailed') }}
      </InlineNotice>
    </form>
  </div>
</template>
