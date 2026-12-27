<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// A widget definition's draft in the channel's own parts: the events as the overlay list editor, and the source
// and the starting settings as two files in the channel code editor. The settings have no schema here (a platform
// widget declares none), so the overlay settings form cannot take them; they stay a JSON file in that editor.
// Save keeps the whole payload as a new version and is the one primary action; Edit JSON is the raw fallback.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchWidgetSamples } from '@/api/widgetCode';
import CodeEditor from '@/components/code-editor/CodeEditorWindow.vue';
import UnsavedAskDialog from '@/components/layout/UnsavedAskDialog.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { CompileFeedback, EditorFiles } from '@/composables/useEditorBridge';
import { ensureWords } from '@/i18n';
import type { JsonObject } from '@/lib/json';
import StringListEditor from '@/views/dashboard/overlays/components/StringListEditor.vue';
import { overlayWords } from '@/views/dashboard/overlays/words';

import AdminPayloadDialog from './AdminPayloadDialog.vue';
import { usePayloadDraft, type KeepPayload } from './usePayloadDraft';
import {
  readSettingsText,
  settingsText,
  WIDGET_ENTRY,
  WIDGET_SETTINGS,
  writeWidgetPayload,
  type WidgetPayload,
} from './widgetPayload';

const props = defineProps<{
  title: string;
  draftKey?: string;
  payload: WidgetPayload;
  keep: KeepPayload;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the draft over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const sourceCode = ref(props.payload.sourceCode);
const settings = ref<JsonObject>(props.payload.defaultSettings);
const events = ref(props.payload.defaultEventSubscriptions);

const wordsReady = ref(false);
const coding = ref(false);
const opening = ref(false);
const samples = ref<JsonObject>({});
const samplesError = ref<string>();

void ensureWords(overlayWords).then(() => {
  wordsReady.value = true;
});

// The fire bar sends the channel's sample events; a failed read still opens the editor, and the bar says so.
async function openCode(): Promise<void> {
  if (opening.value) return;

  opening.value = true;

  try {
    samples.value = await fetchWidgetSamples(channelId.value as string);
    samplesError.value = undefined;
  } catch {
    samplesError.value = t('dashboard.overlays.editor.samplesFailed');
  }

  coding.value = true;
  opening.value = false;
}

function currentJson(): string {
  return writeWidgetPayload({
    sourceCode: sourceCode.value,
    defaultSettings: settings.value,
    defaultEventSubscriptions: events.value,
  });
}

const payloadDraft = usePayloadDraft({ json: currentJson, keep: props.keep });

// The code editor's Save keeps the source and the settings it holds together with the events of the form. After a
// refusal the form goes back to its own copy: the code editor still holds the refused files, as unsaved work.
async function saveFiles(files: EditorFiles): Promise<CompileFeedback> {
  const edited = readSettingsText(files[WIDGET_SETTINGS] ?? '');

  if (edited === null)
    return { ok: false, message: t('dashboard.admin.content.widgetEditor.invalidSettings') };

  const before = { source: sourceCode.value, settings: settings.value };

  sourceCode.value = files[WIDGET_ENTRY] ?? '';
  settings.value = edited;

  const answer = await payloadDraft.save();

  if (!answer.ok) {
    sourceCode.value = before.source;
    settings.value = before.settings;
  }

  return answer;
}
</script>

<template>
  <template v-if="coding">
    <CodeEditor
      :title="title"
      :draft-key="draftKey"
      :entry="WIDGET_ENTRY"
      :files="{ [WIDGET_ENTRY]: sourceCode, [WIDGET_SETTINGS]: settingsText(settings) }"
      language="vue"
      :event-subscriptions="events"
      :fire-samples="samples"
      :fire-samples-error="samplesError"
      :save="saveFiles"
      @close="coding = false"
    />
    <!-- The form is not drawn now, but its unsaved events still ask before another page opens. -->
    <UnsavedAskDialog :guard="payloadDraft.guard" />
  </template>
  <AdminPayloadDialog
    v-else
    data-widget-payload-editor
    class="sm:max-w-xl"
    hook="widget"
    :title="title"
    :description="$t('dashboard.admin.content.widgetEditor.description')"
    :edit-json-text="$t('dashboard.admin.content.widgetEditor.editJson')"
    :ready="wordsReady"
    :draft="payloadDraft"
    @edit-json="(payloadJson, savedJson) => emit('editJson', payloadJson, savedJson)"
    @close="emit('close')"
  >
      <div class="flex flex-col gap-6">
        <section class="grid gap-2">
          <h3 class="text-sm font-medium">
            {{ $t("dashboard.admin.content.widgetEditor.events") }}
          </h3>
          <p class="text-sm text-muted-foreground">
            {{ $t("dashboard.admin.content.widgetEditor.eventsHint") }}
          </p>
          <StringListEditor :items="events" @update="events = $event" />
        </section>
        <section class="grid gap-2">
          <h3 class="text-sm font-medium">
            {{ $t("dashboard.admin.content.widgetEditor.code") }}
          </h3>
          <p class="text-sm text-muted-foreground">
            {{ $t("dashboard.admin.content.widgetEditor.codeHint") }}
          </p>
          <Button
            data-widget-open-code
            type="button"
            variant="outline"
            class="w-fit"
            :loading="opening"
            @click="openCode"
          >
            {{ $t("dashboard.admin.content.widgetEditor.openCode") }}
          </Button>
        </section>
      </div>
  </AdminPayloadDialog>
</template>
