<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of one inbound webhook: the name, the provider kind (fixed once made), the secret that proves a call
// is real, what the call runs (one command, action or pipeline, or an event) and, for a generic provider, where
// its signature and event fields sit.
import ChevronDown from '~icons/nnz/chevron-down';
import { computed, ref, useId } from 'vue';

import TargetPicker from '@/components/layout/TargetPicker.vue';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';

import { useProviderName } from '@/composables/useProviderName';

import { adapters, usesAdvanced, type InboundForm } from '../inboundForm';

defineProps<{ saved: boolean }>();

const form = defineModel<InboundForm>('form', { required: true });

const providerName = useProviderName();
const base = useId();
const generic = computed(() => form.value.adapter === 'Generic');
const advancedOpen = ref(usesAdvanced(form.value));

const requiredPaths = [
  {
    key: 'kindPath',
    tag: 'event-kind-path',
    example: '$.type',
  },
  {
    key: 'idPath',
    tag: 'event-id-path',
    example: '$.id',
  },
] as const;

const signatureFields = [
  {
    key: 'signatureHeader',
    tag: 'signature-header',
    example: 'X-Signature',
  },
  {
    key: 'signaturePrefix',
    tag: 'signature-prefix',
    example: 'sha256=',
  },
  {
    key: 'signingString',
    tag: 'signing-string',
    example: undefined,
  },
  {
    key: 'timestampHeader',
    tag: 'timestamp-header',
    example: undefined,
  },
  {
    key: 'bodyField',
    tag: 'body-secret-field',
    example: undefined,
  },
] as const;
</script>

<template>
  <Field>
    <FieldLabel :for="`${base}-name`">
      {{ $t("dashboard.settings.webhooks.inbound.name") }}
    </FieldLabel>
    <Input :id="`${base}-name`" v-model="form.name" data-field="inbound-name" maxlength="100" />
  </Field>
  <Field>
    <FieldLabel :for="`${base}-adapter`">
      {{ $t("dashboard.settings.webhooks.inbound.adapter") }}
    </FieldLabel>
    <Select v-model="form.adapter" :disabled="saved">
      <SelectTrigger :id="`${base}-adapter`" class="w-full" data-field="inbound-adapter">
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <SelectItem v-for="kind in adapters" :key="kind" :value="kind">
          {{ providerName(kind) }}
        </SelectItem>
      </SelectContent>
    </Select>
  </Field>
  <Field>
    <FieldLabel :for="`${base}-secret`">
      {{ $t("dashboard.settings.webhooks.inbound.secret") }}
      <FieldInfo>
        {{
          saved
            ? $t("dashboard.settings.webhooks.inbound.secretKept")
            : $t("dashboard.settings.webhooks.inbound.secretHelp")
        }}
      </FieldInfo>
    </FieldLabel>
    <Input
      :id="`${base}-secret`"
      v-model="form.secret"
      data-field="inbound-secret"
      type="password"
      autocomplete="off"
    />
  </Field>
  <div v-if="generic" class="grid gap-4 sm:grid-cols-2">
    <Field v-for="field in requiredPaths" :key="field.key">
      <FieldLabel :for="`${base}-${field.key}`">
        {{ $t(`dashboard.settings.webhooks.inbound.${field.key}`) }}
        <span aria-hidden="true" class="text-destructive">{{
          $t("dashboard.settings.webhooks.inbound.requiredMark")
        }}</span>
      </FieldLabel>
      <Input
        :id="`${base}-${field.key}`"
        v-model="form[field.key]"
        :data-field="field.tag"
        class="font-mono"
        required
        :placeholder="field.example"
      />
    </Field>
  </div>
  <Collapsible v-model:open="advancedOpen" class="rounded-lg border border-border">
    <CollapsibleTrigger
      data-advanced-trigger
      class="group flex w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-left text-sm"
    >
      <span class="font-medium">{{ $t("dashboard.settings.webhooks.inbound.advanced") }}</span>
      <ChevronDown
        class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
      />
    </CollapsibleTrigger>
    <CollapsibleContent>
      <div class="grid gap-4 border-t border-border p-3">
        <Field>
          <FieldLabel :for="`${base}-target`">
            {{ $t("dashboard.settings.webhooks.inbound.target") }}
            <FieldInfo>{{ $t("dashboard.settings.webhooks.inbound.targetHelp") }}</FieldInfo>
          </FieldLabel>
          <TargetPicker
            v-model:target="form.target"
            clearable
            data-field="inbound-target"
            :trigger-id="`${base}-target`"
            :kinds="['command', 'pipeline', 'action']"
            :label="$t('dashboard.settings.webhooks.inbound.target')"
          />
        </Field>
        <Field>
          <FieldLabel :for="`${base}-event-type`">
            {{ $t("dashboard.settings.webhooks.inbound.eventType") }}
            <FieldInfo>{{ $t("dashboard.settings.webhooks.inbound.eventTypeHelp") }}</FieldInfo>
          </FieldLabel>
          <Input
            :id="`${base}-event-type`"
            v-model="form.eventType"
            data-field="inbound-event-type"
            class="font-mono"
          />
        </Field>
        <div v-if="generic" class="grid gap-4 sm:grid-cols-2">
          <Field
            v-for="field in signatureFields"
            :key="field.key"
            :class="field.key === 'signingString' && 'sm:col-span-2'"
          >
            <FieldLabel :for="`${base}-${field.key}`">
              {{ $t(`dashboard.settings.webhooks.inbound.${field.key}`) }}
            </FieldLabel>
            <Input
              :id="`${base}-${field.key}`"
              v-model="form[field.key]"
              :data-field="field.tag"
              class="font-mono"
              :placeholder="field.example"
            />
          </Field>
        </div>
      </div>
    </CollapsibleContent>
  </Collapsible>
</template>
