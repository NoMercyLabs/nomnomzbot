<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One overlay: name, badges and what it is, the On/Off switch, the one primary action (copy the
// browser source address), then its settings beside its health and the events it reacts to.
// The address holds a secret token. Copy sends the full address to the clipboard; the page never shows it.
import Check from '~icons/nnz/check';
import Code from '~icons/nnz/code';
import Copy from '~icons/nnz/file-copy';
import Play from '~icons/nnz/play';
import Rotate from '~icons/nnz/rotate';
import { useTimeoutFn } from '@vueuse/core';
import { computed, ref, shallowRef, watch } from 'vue';

import type { JsonObject } from '@/lib/json';
import { useI18n } from 'vue-i18n';

import {
  fetchWidgetBlastRadius,
  useDeleteWidget,
  useDuplicateWidget,
  useRenameWidget,
  useRotateWidgetAddress,
  useSetWidgetEnabled,
  useTestWidgetEvent,
  useUpdateWidgetFromGallery,
  type Widget,
  type WidgetTestResult,
} from '@/api/widgets';
import CodeEditor from '@/components/code-editor/CodeEditorWindow.vue';
import { useEditorLink } from '@/components/code-editor/useEditorLink';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DetailClose from '@/components/layout/DetailClose.vue';
import DetailPane from '@/components/layout/DetailPane.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { useObsRepairsWidgets } from '@/composables/useObsRepairsWidgets';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useFormattedTime } from '@/composables/useTime';
import { errorText } from '@/lib/errors';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';

import OverlaySettings from './OverlaySettings.vue';
import { overlayKind, plainEvent, type OverlayKind } from './overlayKind';
import { useOverlayEditor } from './useOverlayEditor';

const COPIED_MS = 2000;

const props = defineProps<{ widget: Widget }>();

const emit = defineEmits<{
  deleted: [];
  duplicated: [id: string | null];
}>();

function deleted(): void {
  emit('deleted');
}

const { t, te } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const setEnabled = useSetWidgetEnabled(channelId);
const rename = useRenameWidget(channelId);
const remove = useDeleteWidget(channelId, deleted);
const duplicate = useDuplicateWidget(channelId);
const editor = useOverlayEditor(() => props.widget);
const editorLink = useEditorLink({
  ready: () => can('widget:write'),
  open: editor.open,
  isOpen: () => editor.session.value !== null,
  close: editor.close,
});
// What the settings form in the editor holds, so it is still there after another tool window was open.
const editorSettings = shallowRef<JsonObject>();

watch(editor.session, () => {
  editorSettings.value = undefined;
});

const kind = computed<OverlayKind>(() => overlayKind(props.widget.eventSubscriptions));
const builtIn = computed<boolean>(() => props.widget.source === 'first_party');
// The editor's preview reads the widget's saved settings; the API types them as a free-form object.
const editorWidget = computed(() => {
  const source = props.widget.obsSetup;

  return {
    id: props.widget.id,
    name: props.widget.name,
    settings: (props.widget.settings ?? {}) as JsonObject,
    size: source
      ? { width: Number(source.width), height: Number(source.height) }
      : undefined,
  };
});
const ago = useFormattedTime(() => props.widget.lastRanAt, 'relative', { live: true });

const copied = ref(false);
const { start: resetCopied } = useTimeoutFn(
  () => {
    copied.value = false;
  },
  COPIED_MS,
  { immediate: false },
);

async function copyAddress(): Promise<void> {
  if (!props.widget.overlayUrl) return;

  await navigator.clipboard.writeText(props.widget.overlayUrl);
  copied.value = true;
  resetCopied();
}

function toggle(isEnabled: boolean): void {
  setEnabled.mutate({ widgetId: props.widget.id, isEnabled });
}

// The copy opens at once, so the person can start changing it. A refused copy says why where Delete says it.
async function copyOverlay(): Promise<void> {
  deleteError.value = undefined;

  try {
    emit('duplicated', await duplicate.mutateAsync(props.widget.id));
  } catch (failure) {
    deleteError.value = errorText(failure, t);
  }
}

// Delete reads the blast list first and asks; nothing is deleted before the owner confirms.
const confirmOpen = ref(false);
const consequences = ref<string[]>([]);
const deleteError = ref<string | undefined>(undefined);

async function askDelete(): Promise<void> {
  deleteError.value = undefined;

  try {
    const lines = blastLines(
      await fetchWidgetBlastRadius(channelId.value as string, props.widget.id),
      t,
      te,
    );

    consequences.value = lines.length > 0
      ? lines
      : [t('dashboard.overlays.delete.nothing')];

    confirmOpen.value = true;
  } catch (failure) {
    deleteError.value = errorText(failure, t);
  }
}

// The hook reports "deleted" itself (see useDeleteWidget): by the time a callback here would run, the
// refreshed list has already unmounted this pane.
async function confirmDelete(): Promise<void> {
  try {
    await remove.mutateAsync(props.widget.id);
  } catch (failure) {
    deleteError.value = errorText(failure, t);
  }

  confirmOpen.value = false;
}

// An edited built-in overlay keeps its own code when the system version changes; the owner takes the
// update here. The old code stays in the version history, so the change can be rolled back.
const updateFromGallery = useUpdateWidgetFromGallery(channelId);
const updateOpen = ref(false);
const updateError = ref<string | undefined>(undefined);

async function confirmUpdate(): Promise<void> {
  updateError.value = undefined;

  try {
    await updateFromGallery.mutateAsync(props.widget.id);
  } catch (failure) {
    updateError.value = errorText(failure, t);
  }

  updateOpen.value = false;
}

// A new address for this overlay alone. The bot keeps the old one working until graceExpiresAt, and
// the line under the footer says when it stops.
const rotateAddress = useRotateWidgetAddress(channelId);
const addressOpen = ref(false);
const addressError = ref<string | undefined>(undefined);
const graceEnds = ref<string | null>(null);
const graceWhen = useFormattedTime(graceEnds, 'relative', { live: true });

async function confirmNewAddress(): Promise<void> {
  addressError.value = undefined;

  try {
    graceEnds.value = (await rotateAddress.mutateAsync(props.widget.id))?.graceExpiresAt ?? null;
  } catch (failure) {
    addressError.value = errorText(failure, t);
  }

  addressOpen.value = false;
}

const runTone = computed<StatusTone>(() =>
  props.widget.lastRuntimeError
    ? 'bad'
    : 'ok');
const runTitle = computed<string>(() =>
  t(
    props.widget.lastRuntimeError
      ? 'dashboard.overlays.detail.health.failed'
      : 'dashboard.overlays.detail.health.works',
  ),
);
const runNote = computed<string>(() => {
  if (props.widget.lastRuntimeError)
    return props.widget.lastRuntimeError;

  if (!props.widget.lastRanAt)
    return t('dashboard.overlays.detail.health.neverRan');

  return t('dashboard.overlays.detail.health.worksRan', { ago: ago.value });
});

interface HealthLine {
  tone: StatusTone;
  title: string;
  note: string;
}
const repairs = useObsRepairsWidgets();
const attachLine = computed(() => {
  const base: string = 'dashboard.overlays.detail.health';

  if (!props.widget.isEnabled)
    return {
      tone: 'off',
      title: t(`${base}.switchedOff`),
      note: t(`${base}.switchedOffNote`),
    } as const satisfies HealthLine;

  if (props.widget.isAttached)
    return {
      tone: 'ok',
      title: t(`${base}.attached`),
      note: t(`${base}.attachedNote`),
    } as const satisfies HealthLine;

  // The bot reloads a stranded source itself while it controls OBS; without that, the line turns red.
  return {
    tone: repairs.value
      ? 'off'
      : 'bad',
    title: t(`${base}.detached`),
    note: t(`${base}.detachedNote`),
  } as const satisfies HealthLine;
});

const events = computed<string[]>(() => props.widget.eventSubscriptions);

// Test sends the event type to this overlay alone, so the bot fills in its own sample; each row shows
// what happened to this overlay, in the dashboard's own words.
const testEvent = useTestWidgetEvent(channelId);
const testResults = ref<Record<string, string>>({});
const testFailures = ref<Record<string, string>>({});

function testSummary(answer: WidgetTestResult): string {
  const base: string = 'dashboard.overlays.detail.events';

  if (!answer.delivered)
    return t(`${base}.testNotListening`);

  return answer.attached
    ? t(`${base}.testSent`)
    : t(`${base}.testSentDetached`);
}

async function sendTest(eventType: string): Promise<void> {
  try {
    const answer: WidgetTestResult = await testEvent.mutateAsync({
      widgetId: props.widget.id,
      eventType,
    });

    testResults.value = { ...testResults.value, [eventType]: testSummary(answer) };
  } catch (error) {
    testFailures.value = { ...testFailures.value, [eventType]: errorText(error, t) };
    throw error;
  }
}
</script>

<template>
  <DetailPane data-overlay-detail>
    <template #header>
      <div data-page-inset class="flex flex-wrap items-center gap-3">
        <!-- An icon tile shows only with a real icon, here and in the list. -->
        <span
          v-if="kind.icon"
          class="flex size-12 flex-none items-center justify-center rounded-lg bg-muted text-muted-foreground"
        >
          <component :is="kind.icon" class="size-5" aria-hidden="true" />
        </span>
        <!-- flex-1 with a basis: a long description wraps inside the block instead of pushing it onto its own line. -->
        <div class="grid min-w-0 flex-1 basis-64 gap-1">
          <RenameControl
            heading
            :name="widget.name"
            :can-write="can('widget:write')"
            :save="(name: string) => rename.mutateAsync({ widgetId: widget.id, name })"
          />
          <div v-if="kind.icon || builtIn || widget.isCustomized" class="flex flex-wrap items-center gap-2">
            <!-- The catch-all kind ("Overlay") says nothing on the Overlays page, so only a known kind shows. -->
            <Badge v-if="kind.icon" variant="outline">{{
              $t(`dashboard.overlays.kinds.${kind.key}`)
            }}</Badge>
            <Badge v-if="builtIn" variant="outline">{{
              $t("dashboard.overlays.detail.builtIn")
            }}</Badge>
            <Badge v-if="widget.isCustomized" variant="outline">{{
              $t("dashboard.overlays.detail.edited")
            }}</Badge>
          </div>
          <p v-if="widget.description" class="text-sm text-muted-foreground">
            {{ widget.description }}
          </p>
        </div>
        <div class="ml-auto flex flex-wrap items-center gap-3">
          <LabeledSwitch
            v-if="can('widget:write')"
            :label="$t('resourceEditor.enabled')"
            :help="$t('resourceEditor.enabledHelp')"
            :model-value="widget.isEnabled"
            @update:model-value="toggle"
          />
          <StatusBadge
            v-else
            data-overlay-state
            :tone="widget.isEnabled ? 'ok' : 'off'"
            :label="$t(widget.isEnabled ? 'dashboard.overlays.detail.on' : 'dashboard.overlays.detail.off')"
          />
          <div v-if="can('widget:write')" class="grid justify-items-end gap-1">
            <Button as-child variant="outline">
              <RouterLink data-edit-code replace :to="editorLink.to.value">
                <Code aria-hidden="true" />
                {{ $t("dashboard.overlays.detail.editCode") }}
              </RouterLink>
            </Button>
            <InlineNotice v-if="editor.failure.value" tone="error" compact>{{
              editor.failure.value
            }}</InlineNotice>
          </div>
          <div class="grid justify-items-end gap-1">
            <Button :disabled="!widget.overlayUrl" @click="copyAddress">
              <component :is="copied ? Check : Copy" aria-hidden="true" />
              {{
                $t(copied ? "dashboard.overlays.detail.copied" : "dashboard.overlays.detail.copy")
              }}
            </Button>
            <span v-if="!widget.overlayUrl" class="text-sm text-muted-foreground">{{
              $t("dashboard.overlays.detail.noAddress")
            }}</span>
          </div>
          <DetailClose />
        </div>
      </div>
    </template>

    <!-- The update offer is one line across the page, so it never stretches the header beside the actions. -->
    <InlineNotice v-if="widget.galleryUpdateAvailable" data-gallery-update tone="info" class="py-2">
      {{ $t("dashboard.overlays.detail.update.notice") }}
      <template v-if="can('widget:write')" #action>
        <Button
          variant="outline"
          size="sm"
          :disabled="updateFromGallery.isPending.value"
          @click="updateOpen = true"
        >
          {{ $t("dashboard.overlays.detail.update.button") }}
        </Button>
      </template>
    </InlineNotice>
    <InlineNotice v-if="updateError" tone="error" compact>{{ updateError }}</InlineNotice>

    <!-- Settings lead, first in reading order; health and events sit beside them. A grid child does not
         shrink, so no panel scrolls inside itself. -->
    <div class="grid flex-none items-start gap-4 xl:grid-cols-5">
      <OverlaySettings class="xl:col-span-3" :widget="widget" />

      <div class="grid gap-4 xl:col-span-2">
        <PanelCard tier="quiet" pad :title="$t('dashboard.overlays.detail.health.title')">
          <div data-slot="overlay-health" class="grid gap-3 text-sm">
            <div class="grid gap-1">
              <StatusBadge :tone="runTone" :label="runTitle" class="font-medium" />
              <p class="text-muted-foreground wrap-break-word">{{ runNote }}</p>
            </div>
            <div class="grid gap-1">
              <StatusBadge :tone="attachLine.tone" :label="attachLine.title" class="font-medium" />
              <p class="text-muted-foreground">{{ attachLine.note }}</p>
            </div>
          </div>
        </PanelCard>

        <PanelCard
          :title="
            events.length === 1
              ? $t('dashboard.overlays.detail.events.titleOne')
              : $t('dashboard.overlays.detail.events.title', { count: events.length })
          "
          :state="events.length === 0 ? 'empty' : 'ready'"
          :empty-text="$t('dashboard.overlays.detail.events.none')"
        >
          <RowGroup>
            <SummaryRow
              v-for="key in events"
              :key="key"
              :data-event="key"
              :title="plainEvent(key)"
            >
              <template #end>
                <InlineFlow
                  v-if="can('widget:write')"
                  kind="run"
                  right
                  :label="
                    $t('dashboard.overlays.detail.events.testLabel', { event: plainEvent(key) })
                  "
                  :result="testResults[key]"
                  :failure="testFailures[key]"
                  :action="() => sendTest(key)"
                >
                  <Button data-test variant="outline" size="sm">
                    <Play aria-hidden="true" />
                    {{ $t("dashboard.overlays.detail.events.test") }}
                  </Button>
                </InlineFlow>
              </template>
            </SummaryRow>
          </RowGroup>
        </PanelCard>
      </div>
    </div>
    <div v-if="can('widget:write')" data-page-inset class="grid flex-none gap-1 pt-4">
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="$t('dashboard.overlays.delete.button')"
        :confirm-title="$t('dashboard.overlays.delete.title', { name: widget.name })"
        :confirm-description="$t('dashboard.overlays.delete.description')"
        :confirm-action="$t('dashboard.overlays.delete.action')"
        :consequences="consequences"
        :deleting="remove.isPending.value"
        @ask-delete="askDelete"
        @confirm-delete="confirmDelete"
      >
        <template #extra>
          <Button
            data-overlay-duplicate
            variant="outline"
            size="sm"
            :disabled="duplicate.isPending.value"
            @click="copyOverlay"
          >
            <Copy aria-hidden="true" />
            {{ $t("dashboard.overlays.duplicate.button") }}
          </Button>
          <Button
            data-overlay-new-address
            variant="outline"
            size="sm"
            :disabled="!widget.overlayUrl || rotateAddress.isPending.value"
            @click="addressOpen = true"
          >
            <Rotate aria-hidden="true" />
            {{ $t("dashboard.overlays.newAddress.button") }}
          </Button>
        </template>
      </EditorFooter>
      <InlineNotice v-if="deleteError" tone="error" compact>{{ deleteError }}</InlineNotice>
      <InlineNotice v-if="addressError" tone="error" compact>{{ addressError }}</InlineNotice>
      <InlineNotice v-else-if="graceEnds" data-overlay-address-result tone="success" compact>{{
        $t("dashboard.overlays.newAddress.done", { when: graceWhen })
      }}</InlineNotice>
    </div>
    <CodeEditor
      v-if="editor.session.value"
      :title="widget.name"
      :draft-key="`widget.${widget.id}`"
      :files="editor.session.value.project.files"
      :entry="editor.session.value.project.manifest.entry"
      :language="widget.framework"
      :sdk-types="editor.session.value.sdkTypes ?? ''"
      :sdk-types-unavailable="editor.session.value.sdkTypes === null"
      :libraries="editor.session.value.libraries"
      :widget="editorWidget"
      :fire-samples="editor.session.value.samples"
      :fire-samples-error="editor.session.value.samplesError"
      :event-subscriptions="widget.eventSubscriptions"
      :initial-history="editor.session.value.versions"
      :history="editor.history"
      :save="editor.save"
      :preview-action="editor.previewAction"
      :upload-media="can('sounds:write') ? editor.uploadMedia : undefined"
      @close="editorLink.close"
    >
      <template #settings="{ preview, typed }">
        <OverlaySettings
          :widget="widget"
          :typed="typed && { ...editor.session.value.project, files: typed }"
          :unsaved="editorSettings"
          embedded
          @change="(values, edited) => {
            editorSettings = values;
            preview(values, edited);
          }"
        />
      </template>
    </CodeEditor>
    <ConfirmDialog
      v-model:open="updateOpen"
      :title="$t('dashboard.overlays.detail.update.title', { name: widget.name })"
      :consequences="[
        $t('dashboard.overlays.detail.update.replaces'),
        $t('dashboard.overlays.detail.update.keeps'),
        $t('dashboard.overlays.detail.update.history'),
      ]"
      :action="$t('dashboard.overlays.detail.update.action')"
      :pending="updateFromGallery.isPending.value"
      @confirm="confirmUpdate()"
    />
    <ConfirmDialog
      v-model:open="addressOpen"
      :title="$t('dashboard.overlays.newAddress.title', { name: widget.name })"
      :consequences="[
        $t('dashboard.overlays.newAddress.grace'),
        $t('dashboard.overlays.newAddress.others'),
      ]"
      :action="$t('dashboard.overlays.newAddress.action')"
      :pending="rotateAddress.isPending.value"
      @confirm="confirmNewAddress()"
    />
  </DetailPane>
</template>
