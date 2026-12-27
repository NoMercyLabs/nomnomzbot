<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of one outbound webhook: the name, the address (fixed once made) and the events it follows.
// The events come from the bot's catalog, so the streamer ticks them and types nothing blind.
// list-sort-exempt: the events are the checkboxes of a form, grouped by the catalog's own categories.
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { useWebhookEventCatalog, type WebhookEventEntry } from '@/api/webhooks';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Checkbox } from '@/components/ui/checkbox';
import { Field, FieldError, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Spinner } from '@/components/ui/spinner';
import { Textarea } from '@/components/ui/textarea';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { sortedByText } from '@/lib/order';

import { badHeaderLine, type OutboundForm } from '../outboundForm';

defineProps<{ saved: boolean }>();

const form = defineModel<OutboundForm>('form', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const catalog = useWebhookEventCatalog(channelId);
const catalogState = usePanelState(catalog);
const base = useId();

// The server sends resource keys; an older one sends plain text. Use the key when there is one, else the text.
function wordOf(key: string | undefined, plain: string | undefined): string {
  if (key)
    return t(key);

  return plain ?? '';
}

// The catalog is long, so the events sit under their category heading. The headings read A to Z, and so do the
// events under each one.
const groups = computed(() => {
  const byCategory = new Map<string, WebhookEventEntry[]>();

  for (const entry of catalog.data.value ?? []) {
    const category = entry.categoryKey ?? entry.category ?? '';
    const entries = byCategory.get(category) ?? [];

    entries.push(entry);
    byCategory.set(category, entries);
  }

  return sortedByText(
    Array.from(byCategory, ([category, entries]) => ({
      category,
      heading: wordOf(entries[0]?.categoryKey, entries[0]?.category),
      entries: sortedByText(
        entries.map((entry) => ({
          eventType: entry.eventType,
          text: wordOf(entry.labelKey, entry.label) || entry.eventType,
        })),
        (entry) => entry.text,
      ),
    })),
    (group) => group.heading,
  );
});

const badLine = computed(() => badHeaderLine(form.value));

function tick(eventType: string, on: boolean): void {
  const others = form.value.events.filter((kept) => kept !== eventType);

  form.value.events = on
    ? [...others, eventType].sort()
    : others;
}
</script>

<template>
  <Field>
    <FieldLabel :for="`${base}-name`">
      {{ $t("dashboard.settings.webhooks.outbound.name") }}
    </FieldLabel>
    <Input :id="`${base}-name`" v-model="form.name" data-field="name" maxlength="100" />
  </Field>
  <Field>
    <FieldLabel :for="`${base}-host`">
      {{ $t("dashboard.settings.webhooks.outbound.host") }}
      <FieldInfo>{{ $t("dashboard.settings.webhooks.outbound.hostHelp") }}</FieldInfo>
    </FieldLabel>
    <Input
      :id="`${base}-host`"
      v-model="form.fqdn"
      data-field="host"
      class="font-mono"
      :disabled="saved"
      placeholder="hooks.example.com"
    />
  </Field>
  <Field>
    <FieldLabel :for="`${base}-path`">
      {{ $t("dashboard.settings.webhooks.outbound.path") }}
    </FieldLabel>
    <Input
      :id="`${base}-path`"
      v-model="form.path"
      data-field="path"
      class="font-mono"
      :disabled="saved"
      placeholder="/nomnomzbot"
    />
  </Field>
  <fieldset class="grid gap-2">
    <legend class="text-sm font-medium">
      {{ $t("dashboard.settings.webhooks.outbound.eventsTitle") }}
    </legend>
    <p
      v-if="catalogState === 'loading'"
      role="status"
      data-events-loading
      class="flex items-center gap-2 text-sm text-muted-foreground"
    >
      <Spinner aria-hidden="true" />
      {{ $t("dashboard.settings.webhooks.outbound.eventsLoading") }}
    </p>
    <InlineNotice
      v-else-if="catalogState === 'error'"
      data-events-failed
      tone="error"
      :error="catalog.error.value"
      compact
      :on-retry="() => void catalog.refetch()"
    >
      {{ $t("dashboard.settings.webhooks.outbound.eventsFailed") }}
    </InlineNotice>
    <div
      v-for="group in groups"
      :key="group.category"
      :data-event-group="group.category"
      class="grid gap-2"
    >
      <span v-if="group.heading" class="text-sm font-medium text-muted-foreground">{{
        group.heading
      }}</span>
      <div class="grid gap-x-4 gap-y-2 sm:grid-cols-2">
        <label
          v-for="entry in group.entries"
          :key="entry.eventType"
          class="flex items-center gap-2 text-sm"
        >
          <Checkbox
            :data-event="entry.eventType"
            :model-value="form.events.includes(entry.eventType)"
            @update:model-value="tick(entry.eventType, $event === true)"
          />
          {{ entry.text }}
        </label>
      </div>
    </div>
  </fieldset>
  <TemplateField
    v-model="form.bodyTemplate"
    context="webhook"
    data-field="body-template"
    :label="$t('dashboard.settings.webhooks.outbound.bodyTemplate')"
    :help="$t('dashboard.settings.webhooks.outbound.bodyTemplateHelp')"
    :rows="4"
  />
  <LabeledSwitch
    v-model="form.bodyIsJson"
    data-field="body-is-json"
    :label="$t('dashboard.settings.webhooks.outbound.bodyIsJson')"
    :help="$t('dashboard.settings.webhooks.outbound.bodyIsJsonHelp')"
  />
  <Field :data-invalid="badLine !== undefined">
    <FieldLabel :for="`${base}-headers`">
      {{ $t("dashboard.settings.webhooks.outbound.headers") }}
      <FieldInfo>
        {{
          saved
            ? $t("dashboard.settings.webhooks.outbound.headersKept")
            : $t("dashboard.settings.webhooks.outbound.headersHelp")
        }}
      </FieldInfo>
    </FieldLabel>
    <Textarea
      :id="`${base}-headers`"
      v-model="form.headerText"
      data-field="headers"
      class="font-mono"
      rows="3"
      placeholder="X-Token: value"
      :aria-invalid="badLine !== undefined"
    />
    <FieldError v-if="badLine !== undefined">
      {{ $t("dashboard.settings.webhooks.outbound.headersInvalid", { line: badLine }) }}
    </FieldError>
  </Field>
</template>
