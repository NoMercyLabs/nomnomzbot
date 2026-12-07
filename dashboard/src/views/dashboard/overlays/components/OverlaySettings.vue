<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonObject, JsonValue } from '@/lib/json';
// The settings of one overlay, built from the bot's settings schema (12-overlays.html:304-313, 360-361).
// The form itself is the shared SettingsForm; this page gives it the schema, the saved values and the words.
// Without schema fields the saved keys show read-only.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import {
  useSaveWidgetSettings,
  useWidgetSchema,
  type Widget,
  type WidgetSettingsField,
} from '@/api/widgets';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import type { PanelState } from '@/composables/usePanelState';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { humanize } from '@/lib/text';

import SettingsForm from './SettingsForm.vue';
import type { SettingsFormLabels } from './settingsFormLabels';

type Values = JsonObject;

const props = defineProps<{
  widget: Widget;
  unsaved?: Values;
  embedded?: boolean;
}>();
const emit = defineEmits<{ change: [values: Values, edited: boolean] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const schema = useWidgetSchema(channelId, () => props.widget.id);
const save = useSaveWidgetSettings(channelId);

const fields = computed<WidgetSettingsField[]>(() => schema.data.value?.fields ?? []);
const saved = computed<Values>(() => (props.widget.settings ?? {}) as Values);

const labels = computed(() => ({
  title: t('dashboard.overlays.detail.settings.title'),
  unsaved: t('dashboard.overlays.detail.settings.unsaved'),
  allSaved: t('dashboard.overlays.detail.settings.allSaved'),
  saved: t('dashboard.overlays.detail.settings.saved'),
  failed: t('dashboard.overlays.detail.settings.failed'),
  save: t('dashboard.overlays.detail.settings.save'),
}) as const satisfies SettingsFormLabels);

// Without a form the saved values show read-only in words: a nested value is not printed as JSON.
function plainValue(value: JsonValue | undefined): string {
  return value !== null && typeof value === 'object'
    ? t('dashboard.overlays.detail.settings.inCode')
    : String(value);
}

const rawKeys = computed<KeyValueItem[]>(() =>
  Object.entries(saved.value).map(([key, value]) => ({
    label: humanize(key),
    value: plainValue(value),
  }) as const satisfies KeyValueItem),
);

// The bot answers 404 when an overlay declares no settings schema: that is an answer, not a failure,
// so it shows at once instead of after the retries.
const noSchema = computed<boolean>(() => {
  const reason = schema.error.value ?? schema.failureReason.value;

  return reason instanceof ApiError && reason.status === 404;
});

const state = computed<PanelState>(() => {
  if (!noSchema.value && schema.isPending.value)
    return 'loading';

  if (!noSchema.value && schema.isError.value)
    return 'error';

  return fields.value.length === 0 && rawKeys.value.length === 0
    ? 'empty'
    : 'ready';
});

// The saved map travels whole: the form merges its changes over it, so keys the schema does not list are kept.
async function submit(settings: Values): Promise<void> {
  await save.mutateAsync({ widgetId: props.widget.id, settings });
}
</script>

<template>
  <SettingsForm
    data-slot="overlay-settings"
    :fields="fields"
    :saved="saved"
    :owner="widget.id"
    :can-write="can('widget:write')"
    :labels="labels"
    :save="submit"
    :state="state"
    :empty-text="$t('dashboard.overlays.detail.settings.none')"
    :error-text="$t('dashboard.overlays.detail.settings.error')"
    :unsaved="unsaved"
    :embedded="embedded"
    @retry="schema.refetch()"
    @change="(values, edited) => emit('change', values, edited)"
  >
    <div class="grid gap-2 p-2">
      <p class="text-sm text-muted-foreground">
        {{ $t("dashboard.overlays.detail.settings.raw") }}
      </p>
      <KeyValueList :items="rawKeys" />
    </div>
  </SettingsForm>
</template>
