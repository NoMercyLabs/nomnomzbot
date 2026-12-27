<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One script in full. The header (back, name, switch, Edit code) stays in view; only the body scrolls.
// The body: how the last run went, what runs the script, what it can do, a test with its own card, and Delete.
// Edit code opens the code in the editor; the code is never shown as a locked block here.
// Delete reads the blast list first and asks; nothing is deleted before the owner confirms.
// Powers are plain text here: the bot has no per-power switch yet. A script that declares settings in its
// code gets a settings form built from that declaration; a script without any shows no settings section.
// A library never runs, so it has no switch, run facts or test: it shows its import line and what uses it.
import { useQuery, type UseQueryReturnType } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Copy from '~icons/nnz/file-copy';

import {
  fetchBlastRadius,
  useDeleteCodeScript,
  useNewestScriptVersion,
  useRenameCodeScript,
  useSaveScriptSettings,
  useScriptDetail,
  useSetScriptEnabled,
  type BlastRadius,
  type CodeScriptSummary,
} from '@/api/codeScripts';
import type { WidgetSettingsField } from '@/api/widgets';
import CodeEditor from '@/components/code-editor/CodeEditorWindow.vue';
import { readInputs } from '@/components/code-editor/script-inputs';
import { useEditorLink } from '@/components/code-editor/useEditorLink';
import DetailClose from '@/components/layout/DetailClose.vue';
import DetailPane from '@/components/layout/DetailPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { errorText } from '@/lib/errors';
import type { JsonObject } from '@/lib/json';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCan } from '@/composables/useCan';
import { usePanelState } from '@/composables/usePanelState';
import { useFormattedTime } from '@/composables/useTime';

import SettingsForm from '@/views/dashboard/overlays/components/SettingsForm.vue';
import type { SettingsFormLabels } from '@/views/dashboard/overlays/components/settingsFormLabels';

import { blastLines, consequenceLines } from './blastLines';
import { powerLabel } from './powerLabel';
import { inputLines } from './scriptInputs';
import { languageName } from './languageName';
import { isLibrary, libraryImportLine } from './scriptKind';
import ScriptTestCard from './ScriptTestCard.vue';
import type { SessionRun } from './sessionRun';
import { useDuplicateScript } from './useDuplicateScript';
import { useScriptEditor } from './useScriptEditor';
import { useScriptPlanGate } from './useScriptPlanGate';

const props = defineProps<{ scriptId: string; summary?: CodeScriptSummary }>();
const emit = defineEmits<{
  deleted: [];
  duplicated: [id: string | null];
  ran: [run: Omit<SessionRun, 'id'>];
}>();

const { t, te } = useI18n();
const { can } = useCan();
const detail = useScriptDetail(() => props.scriptId);
const setEnabled = useSetScriptEnabled();
const remove = useDeleteCodeScript();
const rename = useRenameCodeScript();
const copying = useDuplicateScript();
const newest = useNewestScriptVersion(() => props.scriptId);
const planGate = useScriptPlanGate();
const editor = useScriptEditor(
  () => props.scriptId,
  () => detail.data.value?.currentVersionId ?? null,
);
const editorLink = useEditorLink({
  ready: () => detail.data.value !== undefined && can('code:script:author') && !planGate.blocked.value,
  open: editor.open,
  isOpen: () => editor.session.value !== null,
  close: editor.close,
});
const blast: UseQueryReturnType<BlastRadius, Error> = useQuery({
  queryKey: computed(() => ['code-scripts', 'blast', props.scriptId]),
  queryFn: () => fetchBlastRadius(props.scriptId),
});

const state = usePanelState(detail, () => false);
const script = computed(() => detail.data.value);
const library = computed<boolean>(() => isLibrary(script.value));
// The detail answer carries no run facts; the list row of the same script does.
const ago = useFormattedTime(() => props.summary?.lastRanAt, 'relative', { live: true });

const runTone = computed<StatusTone>(() => {
  if (props.summary?.lastRuntimeError)
    return 'bad';

  return props.summary?.lastRanAt
    ? 'ok'
    : 'off';
});
const runTitle = computed<string>(() => {
  if (props.summary?.lastRuntimeError)
    return t('dashboard.scripts.detail.runFailed');

  if (!props.summary?.lastRanAt)
    return t('dashboard.scripts.list.neverRun');

  return t('dashboard.scripts.detail.runWorked', { when: ago.value });
});

const facts = computed<KeyValueItem[]>(() => [
  { label: t('dashboard.scripts.detail.version'), value: script.value?.currentVersion?.version },
  {
    label: t('dashboard.scripts.detail.language'),
    value: languageName(script.value?.language ?? ''),
  },
]);
const source = computed<string>(() => script.value?.currentVersion?.sourceCode ?? '');
const reads = computed<string[]>(() => inputLines(readInputs(source.value), t, te));
const powers = computed<string[]>(() =>
  (script.value?.currentVersion?.declaredCapabilities ?? []).map((key) => powerLabel(key, t, te)),
);
// The script's own saved versions are part of the delete list, but they do not run the script.
const OWN_VERSIONS = 'blast_radius_category_code_script_versions';
const usedBy = computed<string[]>(() =>
  blast.data.value
    ? blastLines(
        {
          ...blast.data.value,
          categories: blast.data.value.categories.filter(
            (category) => category.categoryKey !== OWN_VERSIONS,
          ),
        },
        t,
        te,
      )
    : [],
);
// A refused save never becomes the live version, so its errors are on the newest one.
const refusedErrors = computed(() =>
  newest.data.value?.validationStatus === 'rejected'
    ? newest.data.value.validationErrors
    : [],
);
const problems = computed<string[]>(() =>
  refusedErrors.value.map((problem) =>
    problem.line == null
      ? problem.message
      : t('dashboard.scripts.detail.problems.errorLine', {
          line: Number(problem.line),
          message: problem.message,
        }),
  ),
);

const saveSettings = useSaveScriptSettings();
const settingsFields = computed<WidgetSettingsField[]>(() => script.value?.settingsFields ?? []);
const settingsValues = computed<JsonObject>(
  () => (script.value?.settingsValues ?? {}) as JsonObject,
);
const settingsLabels = computed(() => ({
  title: t('dashboard.scripts.detail.settings.title'),
  unsaved: t('dashboard.scripts.detail.settings.unsaved'),
  allSaved: t('dashboard.scripts.detail.settings.allSaved'),
  saved: t('dashboard.scripts.detail.settings.saved'),
  failed: t('dashboard.scripts.detail.settings.failed'),
  save: t('dashboard.scripts.detail.settings.save'),
}) as const satisfies SettingsFormLabels);

async function submitSettings(values: JsonObject): Promise<void> {
  await saveSettings.mutateAsync({ id: props.scriptId, values });
}

function toggle(isEnabled: boolean): void {
  setEnabled.mutate({ id: props.scriptId, isEnabled });
}

const confirmOpen = ref(false);
const consequences = ref<string[]>([]);
const deleteError = ref<string | undefined>(undefined);

// The copy is a script of its own: it starts switched off and unshared.
const copyOff = computed<string | undefined>(() => {
  if (planGate.blocked.value)
    return planGate.reason.value;

  if (!script.value)
    return t('common.off.waitForData');

  return script.value.currentVersion
    ? undefined
    : t('common.off.saveVersion');
});

async function copyScript(): Promise<void> {
  const original = script.value;

  if (!original) return;

  deleteError.value = undefined;

  const name = t('dashboard.scripts.detail.copyName', { name: original.name });
  const copy = await copying.duplicate(original, name);

  if (copy.ok) {
    emit('duplicated', copy.id);
  } else {
    deleteError.value = copy.message;
  }
}

async function askDelete(): Promise<void> {
  deleteError.value = undefined;

  try {
    const radius = await fetchBlastRadius(props.scriptId);

    consequences.value = consequenceLines(radius, t, te, t('dashboard.scripts.delete.nothing'));

    confirmOpen.value = true;
  } catch (failure) {
    deleteError.value = errorText(failure, t);
  }
}

function confirmDelete(): void {
  remove.mutate(props.scriptId, {
    onSuccess: (): void => {
      confirmOpen.value = false;
      emit('deleted');
    },
    onError: (failure: Error): void => {
      confirmOpen.value = false;
      deleteError.value = errorText(failure, t);
    },
  });
}
</script>

<template>
  <PanelCard
    v-if="!script"
    data-slot="script-detail"
    class="flex-1"
    tier="lead"
    pad
    :title="$t('dashboard.scripts.detail.title')"
    :state="state"
    :empty-text="$t('dashboard.scripts.detail.notFound')"
    :error-text="detail.error.value ? errorText(detail.error.value, t) : undefined"
    @retry="detail.refetch()"
  />

  <DetailPane
    v-else
    data-slot="script-detail"
    class="max-md:flex-none max-md:**:data-[slot=detail-pane-body]:flex-none max-md:**:data-[slot=detail-pane-body]:overflow-visible"
  >
    <template #header>
      <div data-page-inset class="flex flex-wrap items-center gap-3">
        <RenameControl
          heading
          class="min-w-0"
          :name="script.name"
          :can-write="can('code:script:author')"
          :save="(name: string) => rename.mutateAsync({ id: scriptId, name })"
        />
        <div class="ml-auto flex flex-wrap items-center gap-3">
          <LabeledSwitch
            v-if="can('code:script:author') && !library"
            :label="$t('resourceEditor.enabled')"
            :help="$t('resourceEditor.enabledHelp')"
            :model-value="script.isEnabled"
            :disabled="planGate.blocked.value && !script.isEnabled"
            @update:model-value="toggle"
          />
          <!-- A disabled button gets no pointer events, so the span carries the reason. -->
          <span v-if="can('code:script:author')" class="inline-flex" :title="planGate.reason.value">
            <Button v-if="planGate.blocked.value" disabled>
              {{ $t('dashboard.scripts.detail.edit') }}
            </Button>
            <Button v-else as-child>
              <RouterLink data-edit-code replace :to="editorLink.to.value">
                {{ $t('dashboard.scripts.detail.edit') }}
              </RouterLink>
            </Button>
          </span>
          <DetailClose />
        </div>
      </div>
    </template>

    <PanelCard
      class="shrink-0"
      tier="lead"
      pad
      :title="library ? $t('dashboard.scripts.library.title') : $t('dashboard.scripts.detail.title')"
    >
      <div class="grid gap-5 text-sm">
        <section v-if="library" class="grid gap-2" data-slot="library-import">
          <h3 class="font-semibold">{{ $t('dashboard.scripts.library.import') }}</h3>
          <code class="font-mono wrap-break-word select-all">{{ libraryImportLine(script.name) }}</code>
        </section>
        <div v-else class="grid gap-1">
          <StatusBadge :tone="runTone" :label="runTitle" class="font-medium" />
          <p v-if="summary?.lastRuntimeError" class="text-muted-foreground wrap-break-word">
            {{ summary.lastRuntimeError }}
          </p>
          <p class="text-muted-foreground">
            {{ script.description || $t('dashboard.scripts.detail.noDescription') }}
          </p>
        </div>

        <ul v-if="problems.length > 0" data-slot="script-problems" class="grid gap-1 text-destructive">
          <li v-for="problem in problems" :key="problem">{{ problem }}</li>
        </ul>
        <InlineNotice v-if="editor.missing.value" tone="error" compact>
          {{ $t('dashboard.scripts.detail.notFound') }}
        </InlineNotice>

        <section class="grid gap-2" data-slot="script-used-by">
          <h3 class="font-semibold">
            {{ library ? $t('dashboard.scripts.library.usedBy') : $t('dashboard.scripts.detail.usedBy.title') }}
          </h3>
          <ul v-if="usedBy.length > 0" class="grid gap-1">
            <li v-for="line in usedBy" :key="line">{{ line }}</li>
          </ul>
          <p v-else-if="blast.isSuccess.value" class="text-muted-foreground">
            {{ library ? $t('dashboard.scripts.library.unused') : $t('dashboard.scripts.detail.usedBy.none') }}
          </p>
          <InlineNotice v-else-if="blast.isError.value"
                        tone="error"
                        :error="blast.error.value"
                        compact
                        data-used-by-error
                        :on-retry="() => void blast.refetch()"
          >
            {{ $t('dashboard.scripts.detail.usedBy.error') }}
          </InlineNotice>
          <Skeleton v-else class="h-5 w-48" data-used-by-loading />
        </section>

        <section v-if="reads.length > 0 && !library" class="grid gap-2" data-slot="script-reads">
          <h3 class="font-semibold">{{ $t('dashboard.scripts.detail.reads.title') }}</h3>
          <ul class="grid gap-1">
            <li v-for="line in reads" :key="line">{{ line }}</li>
          </ul>
        </section>

        <section v-if="!library" class="grid gap-2" data-slot="script-powers">
          <h3 class="font-semibold">{{ $t('dashboard.scripts.detail.powers.title') }}</h3>
          <ul v-if="powers.length > 0" class="grid gap-1">
            <li v-for="power in powers" :key="power">{{ power }}</li>
          </ul>
          <p v-else class="text-muted-foreground">
            {{ $t('dashboard.scripts.detail.powers.none') }}
          </p>
        </section>

        <KeyValueList :items="facts" />

        <InlineNotice v-if="deleteError" tone="error" compact>{{ deleteError }}</InlineNotice>
      </div>
    </PanelCard>

    <SettingsForm
      v-if="settingsFields.length > 0 && can('code:script:author')"
      data-slot="script-settings"
      class="shrink-0"
      :fields="settingsFields"
      :saved="settingsValues"
      :owner="scriptId"
      :can-write="can('code:script:author')"
      :labels="settingsLabels"
      :save="submitSettings"
    />

    <ScriptTestCard
      v-if="!library"
      :script-id="scriptId"
      :script-name="script.name"
      :source="source"
      @ran="emit('ran', $event)"
    />

    <div data-page-inset
         data-slot="script-footer"
         class="mt-2 flex flex-none pt-4"
    >
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="can('code:script:author') ? $t('dashboard.scripts.detail.delete') : undefined"
        :unsaved="library ? undefined : $t('dashboard.scripts.detail.limits')"
        :confirm-title="$t('dashboard.scripts.delete.title', { name: script?.name ?? '' })"
        :confirm-description="$t('dashboard.scripts.delete.description')"
        :confirm-action="$t('dashboard.scripts.delete.action')"
        :consequences="consequences"
        :deleting="remove.isPending.value"
        @ask-delete="askDelete"
        @confirm-delete="confirmDelete"
      >
        <template #extra>
          <Button
            v-if="can('code:script:author')"
            data-slot="script-duplicate"
            variant="outline"
            size="sm"
            :loading="copying.pending.value"
            :disabled-reason="copyOff"
            @click="copyScript"
          >
            <Copy aria-hidden="true" />
            {{ $t('dashboard.scripts.detail.duplicate') }}
          </Button>
        </template>
      </EditorFooter>
    </div>
  </DetailPane>

  <CodeEditor
    v-if="editor.session.value"
    :title="script?.name ?? ''"
    :draft-key="`script.${scriptId}`"
    :files="editor.session.value.project.files"
    :entry="editor.session.value.project.manifest.entry"
    :sdk-types="editor.session.value.sdkTypes ?? ''"
    :sdk-types-unavailable="editor.session.value.sdkTypes === null"
    :libraries="editor.session.value.libraries"
    :initial-history="editor.session.value.versions"
    :history="editor.history"
    :save="editor.save"
    :test-run="library ? undefined : editor.testRun"
    @close="editorLink.close"
  />
</template>
