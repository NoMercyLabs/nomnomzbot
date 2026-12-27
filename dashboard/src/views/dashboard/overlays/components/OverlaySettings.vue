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
import type { WidgetProject } from '@/api/widgetCode';
import {
  useSaveWidgetSettings,
  useWidgetSchema,
  type Widget,
  type WidgetSettingsField,
} from '@/api/widgets';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import type { PanelState } from '@/composables/usePanelState';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { humanize } from '@/lib/text';

import { overlayWords } from '../words';

import SettingsForm from './SettingsForm.vue';
import type { SettingsFormLabels } from './settingsFormLabels';
import { useDraftSchema } from './useDraftSchema';

void ensureWords(overlayWords);

type Values = JsonObject;

// The notice above the form makes two roots; a class from the page belongs to the form.
defineOptions({ inheritAttrs: false });

const props = defineProps<{
  widget: Widget;
  unsaved?: Values;
  embedded?: boolean;
  // The project as it is typed in the code editor; the form follows it before a save.
  typed?: WidgetProject;
}>();
const emit = defineEmits<{ change: [values: Values, edited: boolean] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const schema = useWidgetSchema(channelId, () => props.widget.id);
const typedForm = useDraftSchema(channelId, () => props.widget.id, () => props.typed);
const save = useSaveWidgetSettings(channelId);

const fields = computed<WidgetSettingsField[]>(() =>
  (typedForm.schema.value ?? schema.data.value)?.fields ?? []);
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
// so it shows at once instead of after the retries. The form of the typed code needs no saved one.
const noSchema = computed<boolean>(() => {
  if (typedForm.schema.value)
    return true;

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
  <InlineNotice v-if="typedForm.problem.value" data-typed-form-problem tone="warning" compact>
    {{ $t('dashboard.overlays.detail.settings.notRead', { reason: typedForm.problem.value }) }}
  </InlineNotice>
  <SettingsForm
    v-bind="$attrs"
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
    :error="schema.error.value"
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
