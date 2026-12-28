<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One pipeline on the workbench (5-workbench.html): the steps to add, what starts it, its steps in the order
// the engine walks them with every check split into lanes, and the picked step in detail beside the canvas.
// Narrower than a laptop the palette and the details slide in as drawers, and the back button closes them.
import Add from '~icons/nnz/add';
import ClockBackward from '~icons/nnz/clock-backward';
import Undo from '~icons/nnz/arrow-back-up';
import Redo from '~icons/nnz/arrow-forward-up';
import Flag from '~icons/nnz/flag';
import Lightning from '~icons/nnz/lightning';
import Play from '~icons/nnz/play';
import { until } from '@vueuse/core';
import { toast } from 'vue-sonner';
import { computed, nextTick, provide, ref, shallowRef, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router';

import { toastWithUndo } from '@/composables/useActionToast';
import { useChannelAccess } from '@/api/access';
import { ApiError } from '@/api/errors';
import {
  useBlastRadius,
  usePipeline,
  usePipelineCatalog,
  useSavePipeline,
  useTestRunPipeline,
  type PipelineStep,
  type PipelineTestRun,
  type PipelineInput,
} from '@/api/pipelines';
import type { JsonValue } from '@/lib/json';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DateTime from '@/components/layout/DateTime.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import SidePanel from '@/components/layout/SidePanel.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useDraftStorage } from '@/composables/useDraftStorage';
import { useScreenFrom } from '@/composables/useLayout';
import { useOffReason } from '@/composables/useOffReason';
import { usePageView } from '@/composables/usePageView';
import { claimError, errorText } from '@/lib/errors';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { useShortcut } from '@/composables/useShortcut';
import { merge } from '@/lib/array';

import { firstEmptyCheck } from './components/checkRules';
import InsertPoint from './components/InsertPoint.vue';
import { focusFirstEmptyField, newAction, newBlock, type AddableBlock } from './components/newSteps';
import { newPath } from './components/onlyIfLanes';
import { STEP_SEARCH_KEY } from './components/stepGroups';
import LiveRunConfirm from './components/LiveRunConfirm.vue';
import LiveRunResult from './components/LiveRunResult.vue';
import PipelineDeleteButton from './components/PipelineDeleteButton.vue';
import PipelinePowerSwitch from './components/PipelinePowerSwitch.vue';
import PipelineSummary from './components/PipelineSummary.vue';
import PipelineInputsEditor from './components/PipelineInputsEditor.vue';
import RunsPanel from './components/RunsPanel.vue';
import StepCard from './components/StepCard.vue';
import { declaredVariables, earlierTexts } from './components/stepChain';
import StepInspector from './components/StepInspector.vue';
import { laneEnd, type MintId, type Spot, type StepPatch } from './components/stepEdits';
import StepPalette from './components/StepPalette.vue';
import { runMarks, runSummary } from './components/stepRun';
import TestRunInput from './components/TestRunInput.vue';
import {
  buildStepTree,
  findNode,
  isLaneHead,
  FOLD_ALL,
  findStepNode,
  keyboardSpot,
  locateStep,
  type MoveDirection,
  pathPosition,
  pathWeights,
  type StepLane,
  type StepNode,
} from './components/stepTree';
import { startSources } from './components/stepWords';
import { vLaneDrag } from './components/useStepDrag';
import { useStepDraft } from './useStepDraft';

const { t } = useI18n();
const { saveOff } = useOffReason();
const route = useRoute();
const router = useRouter();
const { channelId } = useCurrentChannel();
const id = computed(() => String(route.params.id));
const page = 'dashboard.pipelines.workbench';

// Runs lists what the pipeline did when it really ran, in a side panel beside the steps (owner 2026-10-17:
// "can runs not be a side pannel?"). The address keeps ?view=runs, so a link opens it.
const VIEWS = ['steps', 'runs'] as const satisfies readonly string[];
const view = usePageView(VIEWS);
const runsOpen = computed<boolean>({
  get: () => view.value === 'runs',
  set: (open: boolean) => {
    if (open === (view.value === 'runs')) return;

    view.value = open
      ? 'runs'
      : 'steps';
  },
});

const pipeline = usePipeline(channelId, id);
const catalog = usePipelineCatalog(channelId);
const radius = useBlastRadius(channelId, id);
const saving = useSavePipeline(channelId);
const access = useChannelAccess(channelId);
const canWrite = computed(() => access.can('pipelines:write'));

const draft = useStepDraft(pipeline.data);
const inputDraft = shallowRef<PipelineInput[]>([]);
const savedInputs = ref('[]');

watch(() => pipeline.data.value?.inputs, (inputs) => {
  if (!inputs) return;

  inputDraft.value = inputs.map((input) => ({ ...input }));
  savedInputs.value = JSON.stringify(inputs);
}, { immediate: true });

const inputDirty = computed(() => JSON.stringify(inputDraft.value) !== savedInputs.value);
const dirty = computed(() => draft.dirty.value || inputDirty.value);

// Unsaved steps survive a reload in this browser, one entry per channel and pipeline.
const stored = useDraftStorage<PipelineStep[]>(
  () =>
    channelId.value && `${channelId.value}.${id.value}`,
  draft.steps,
  draft.dirty,
  () =>
    pipeline.data.value?.updatedAt,
);

function restoreDraft(): void {
  const restored = stored.restore();

  if (restored) {
    draft.replace(restored);
  }
}

const state = usePanelState(pipeline);
const tree = computed(() => buildStepTree(draft.steps.value));
const stepCount = computed(() => draft.steps.value.length);
const runOff = computed<string | undefined>(() => {
  if (!canWrite.value)
    return t('common.readOnly');

  return stepCount.value === 0
    ? t('common.off.addStep')
    : undefined;
});

const descriptors = computed(
  () =>
    new Map(
      (catalog.data.value?.actions ?? []).map((action) => [
        action.type,
        action,
      ]),
    ),
);

const sources = computed(() => startSources(radius.data.value));

const starts = computed(() => {
  if (sources.value.length === 0)
    return t('dashboard.pipelines.workbench.starts.none');

  const named = sources.value.map((source) =>
    t(`dashboard.pipelines.workbench.starts.${source.kind}`, { name: source.name }),
  );

  return t('dashboard.pipelines.workbench.starts.sentence', { sources: named.join(', ') });
});

// The open step lives in the address (?step=<step id>) as a pane: opening it is one history step, so Back closes
// it, and a page that sends the person away for one step's sake (the script editor) can bring them back to it.
// The drawer is a layer, so the pane and the layer share that step.
const pane = useQueryPane('step', [], { inLayer: true });
const selected = computed(() => {
  const open = pane.id.value;

  return open === null
    ? undefined
    : findStepNode(tree.value, open);
});
const selectedKey = computed(() => selected.value?.key ?? null);

// The drawer closes by back, a tap outside or Escape; closing it lets go of the step.
const inspecting = computed<boolean>({
  get: () => selected.value !== undefined,
  set: (open: boolean) => {
    if (!open) {
      pane.close();
    }
  },
});

// Runs and the step details share the right side, so one opening closes the other.
watch(runsOpen, (open: boolean) => {
  if (open && pane.id.value !== null) {
    pane.close();
  }
});

function pick(key: string): void {
  runsOpen.value = false;

  const step = findNode(tree.value, key)?.step;

  pane.select(key === selectedKey.value
    ? null
    : step?.id);
}

function duplicate(): void {
  const step = selected.value?.step;

  if (step?.id) {
    draft.duplicate(step.id);
  }
}

function copy(): void {
  const step = selected.value?.step;

  if (step?.id && !isLaneHead(step)) {
    draft.copy(step.id);
  }
}

// The shortcuts reach an open case or path too: a paste there would put a step beside the lanes.
function paste(): void {
  const step = selected.value?.step;

  if (step && isLaneHead(step)) return;

  const pasted = draft.paste(step?.id);

  if (pasted) {
    pane.select(pasted);
  }
}

function patch(change: StepPatch): void {
  const step = selected.value?.step;

  if (step?.id) {
    draft.patch(step.id, change);
  }
}

// Cards are keyed by their place, so after a move the open step and the focus follow the step by its id.
const moved = ref('');

async function moveTo(stepId: string, to: Spot): Promise<void> {
  draft.move(stepId, to);

  const place = locateStep(tree.value, stepId);

  moved.value = place
    ? t(`${page}.drag.moved`, place)
    : '';

  await nextTick();
  document.querySelector<HTMLElement>(`[data-step-id="${stepId}"] [data-step-handle]`)?.focus();
}

function nudge(stepId: string, direction: MoveDirection): void {
  const to = keyboardSpot(tree.value, stepId, direction);

  if (to) {
    void moveTo(stepId, to);
  }
}

function remove(): void {
  const step = selected.value?.step;

  if (!step?.id) return;

  pane.close();
  draft.remove(step.id);
  toastWithUndo(t(`${page}.removed`), draft.undo);
}

const paletteOpen = ref(false);

// The steps never move when a step opens (Stoney 2026-10-20: "the pipeline editor needs to not layout shift
// when toggeling the change pannel"): the details keep their column while no step is open, and the palette
// (256px) sits beside only on a window that holds all three columns; on a laptop it waits in its drawer.
const paletteBeside = useScreenFrom('threePanels');
const wide = useScreenFrom('wide');

// The text earlier steps hold, so the open step can use the same words instead of a typed copy.
const earlier = computed(() =>
  selectedKey.value === null
    ? []
    : earlierTexts(tree.value, selectedKey.value, descriptors.value));
// The variables earlier steps write; the open step's template fields accept them as known names.
const inputNames = computed(() => inputDraft.value.map((input) => input.name).filter(Boolean));
const variables = computed(() => {
  if (selectedKey.value === null)
    return [];

  const declared = declaredVariables(tree.value, selectedKey.value, descriptors.value);

  return Array.from(merge(inputNames.value, declared));
});
const palette = useTemplateRef<InstanceType<typeof StepPalette>>('palette');

// Folds or opens the lanes of every card at once, so a long pipeline reads as its top steps.
const foldAll = ref(false);

provide(FOLD_ALL, foldAll);

const foldAllLabel = computed(() => {
  const action = foldAll.value
    ? 'openAll'
    : 'closeAll';

  return t(`${page}.fold.${action}`);
});

// The spot the person chose to add at (a lane end or before a step), with its words; none adds at the end of
// the top level. The spot is read at the pick, so it follows the steps as they are then.
const target = ref<{ spot: () => Spot; label: string } | null>(null);

watch(paletteOpen, (open: boolean) => {
  if (!open) {
    target.value = null;
  }
});

async function openPalette(): Promise<void> {
  paletteOpen.value = true;
  await nextTick();
  palette.value?.focus();
}

function addTo(lane: StepLane, label: string): void {
  target.value = {
    spot: () =>
      laneEnd(draft.steps.value, lane.parentId, lane.branch),
    label,
  };

  void openPalette();
}

// A new path goes at the end of the switch or random block; one undo takes it back.
function addPath(blockId: string): void {
  const kind = draft.steps.value.find((each) =>
    each.id === blockId)?.block_kind;

  if (kind !== 'switch' && kind !== 'random_branch') return;

  draft.add(
    (mint) => newPath(kind, mint),
    laneEnd(draft.steps.value, blockId, null),
  );
}

// A path leaves with the steps inside it; one undo brings it back.
function removePath(caseId: string): void {
  draft.remove(caseId);
  toastWithUndo(t(`${page}.removed`), draft.undo);
}

// The plus above a top-level step: the pick takes that step's place and the steps after it move down.
function insertBefore(node: StepNode): void {
  target.value = {
    spot: () =>
      ({
        parentId: null,
        branch: null,
        order: node.step.order,
      }),
    label: t(`${page}.palette.before`, { number: node.number }),
  };

  void openPalette();
}

// The step search answers "/" here, so the key also opens the palette from its closed drawer.
useShortcut(STEP_SEARCH_KEY, () => {
  if (canWrite.value) {
    void openPalette();
  }
});

// A new step opens in the details at once, with its first empty field ready to type in.
async function added(id: string | null): Promise<void> {
  const node = id === null
    ? undefined
    : findStepNode(tree.value, id);

  paletteOpen.value = false;
  target.value = null;
  pane.select(node?.step.id);

  if (!node) return;

  // The open step lives in the address, so the details show it once the route has moved.
  await until(selectedKey).toBe(node.key, { timeout: 1000 });
  await nextTick();
  focusFirstEmptyField(document.querySelector('[data-step-inspector]'));
}

function addAction(type: string): void {
  const make = (mint: MintId): PipelineStep[] => newAction(type, mint);
  const id = draft.add(make, target.value?.spot());

  void added(id);
}

function addBlock(kind: AddableBlock): void {
  const make = (mint: MintId): PipelineStep[] => newBlock(kind, mint);
  const id = draft.add(make, target.value?.spot());

  void added(id);
}

// The test run dry-runs the draft as it is now: side effects are only recorded. Its marks show on the canvas
// until the draft changes, because then they would describe steps that are no longer there.
const testing = useTestRunPipeline(channelId);
const lastRun = ref<PipelineTestRun | null>(null);
const runCount = ref(0);
const runInput = ref<Record<string, string>>({});
const runValues = ref<Record<string, JsonValue>>({});
const testRunInputs = useTemplateRef<InstanceType<typeof TestRunInput>>('testRunInputs');
const marks = computed(() =>
  lastRun.value === null
    ? null
    : runMarks(lastRun.value));
const summary = computed(() =>
  lastRun.value === null
    ? null
    : runSummary(lastRun.value));

watch(draft.steps, () => {
  lastRun.value = null;
  liveError.value = null;
});

// A live run runs the real actions, so it asks first. Dry stays the default, and nothing remembers a live choice.
const RUN_MODES = ['dry', 'live'] as const satisfies readonly string[];

type RunMode = (typeof RUN_MODES)[number];

const runMode = ref<RunMode>('dry');
const liveOpen = ref(false);
const liveError = ref<string | null>(null);
const modeOptions = computed(() =>
  RUN_MODES.map((value) =>
    ({ value, label: t(`${page}.run.mode.${value}`) })));

const testLabel = computed(() => {
  if (lastRun.value !== null)
    return t(`${page}.run.clear`);

  return runMode.value === 'live'
    ? t(`${page}.run.startLive`)
    : t(`${page}.run.start`);
});

// 409: one live run of this pipeline is still going. 403: the person may not run it live.
const LIVE_ERRORS = {
  409: 'inProgress',
  403: 'forbidden',
} as const satisfies Record<number, string>;

function liveErrorOf(error: Error): string | null {
  const key = error instanceof ApiError && error.status !== undefined
    ? (LIVE_ERRORS as Record<number, string | undefined>)[error.status]
    : undefined;

  return key === undefined
    ? null
    : t(`${page}.live.${key}`);
}

async function testRun(): Promise<void> {
  liveError.value = null;
  liveOpen.value = false;

  try {
    lastRun.value = await testing.mutateAsync({
      id: id.value,
      variables: runInput.value,
      ...(Object.keys(runValues.value).length > 0
        ? { inputs: runValues.value }
        : {}),
      ...(inputDirty.value
        ? { inputDefinitions: inputDraft.value }
        : {}),
      graph: { steps: draft.steps.value },
      mode: runMode.value === 'live'
        ? 'live'
        : undefined,
    });

    runCount.value += 1;
  } catch (error: unknown) {
    const line = runMode.value === 'live' && error instanceof Error
      ? liveErrorOf(error)
      : null;

    if (line !== null) {
      claimError(error);
      liveError.value = line;

      return;
    }

    toast.error(error instanceof Error
      ? errorText(error, t)
      : t(`${page}.run.failedToStart`));
  }
}

// One step on its own: the bot runs only that action, captured, and the inspector shows what it did.
const stepTested = ref<PipelineTestRun | null>(null);
const stepTesting = ref(false);

watch(() => selected.value?.step.id, () => {
  stepTested.value = null;
});

async function testStep(): Promise<void> {
  const action = selected.value?.step.action;

  if (!action) return;

  stepTesting.value = true;

  try {
    stepTested.value = await testing.mutateAsync({
      id: id.value,
      variables: runInput.value,
      step: action,
    });
  } catch (error: unknown) {
    toast.error(error instanceof Error
      ? errorText(error, t)
      : t(`${page}.run.failedToStart`));
  } finally {
    stepTesting.value = false;
  }
}

function continueRun(): void {
  if (runMode.value === 'live') {
    liveOpen.value = true;
  } else {
    void testRun();
  }
}

function startRun(): void {
  if (inputDraft.value.length > 0) {
    testRunInputs.value?.show();

    return;
  }

  continueRun();
}

function toggleRun(): void {
  if (lastRun.value === null) {
    startRun();
  } else {
    lastRun.value = null;
  }
}

// A save on top of a newer version was refused: read that version and ask keep mine or load theirs.
async function askAboutNewerVersion(): Promise<void> {
  const latest = await pipeline.refetch();

  if (latest.data) {
    draft.ask(latest.data);
  }
}

async function save(): Promise<void> {
  // A field hands its typed value over when it is left, so Ctrl+S in a field leaves it first.
  if (document.activeElement instanceof HTMLElement) {
    document.activeElement.blur();
  }

  if (!dirty.value || !canWrite.value) return;

  // The server refuses a check with no rules (EMPTY_CHECK), so open that card instead of sending it.
  const emptyCheckId = firstEmptyCheck(draft.steps.value);

  if (emptyCheckId !== null) {
    runsOpen.value = false;
    pane.select(emptyCheckId);
    toast.error(t(`${page}.check.emptyOnSave`));

    return;
  }

  try {
    const stepsDirty = draft.dirty.value;

    await draft.keepOnFailure((steps) =>
      saving.mutateAsync({
        id: id.value,
        expectedUpdatedAt: draft.basedOn.value,
        ...(stepsDirty
          ? { graph: { steps } }
          : {}),
        ...(inputDirty.value
          ? { inputs: inputDraft.value }
          : {}),
      }));

    toast.success(t(`${page}.saved`));
  } catch (error: unknown) {
    // Any other refusal is shown by the save itself.
    if (error instanceof ApiError && error.serverCode === 'CONCURRENCY_CONFLICT') {
      claimError(error);
      await askAboutNewerVersion();
    }
  }
}

useShortcut(
  {
    key: 'z',
    mod: true,
    label: `${page}.shortcuts.undo`,
  },
  (event: KeyboardEvent) => {
    if (event.shiftKey) {
      draft.redo();
    } else {
      draft.undo();
    }
  },
);

useShortcut(
  {
    key: 'y',
    mod: true,
    label: `${page}.shortcuts.redo`,
  },
  draft.redo,
);

useShortcut(
  {
    key: 'c',
    mod: true,
    label: `${page}.shortcuts.copy`,
  },
  () => {
    if (canWrite.value) {
      copy();
    }
  },
);

useShortcut(
  {
    key: 'v',
    mod: true,
    label: `${page}.shortcuts.paste`,
  },
  () => {
    if (canWrite.value) {
      paste();
    }
  },
);

useShortcut(
  {
    key: 'a',
    label: `${page}.shortcuts.add`,
  },
  () => {
    if (canWrite.value) {
      void openPalette();
    }
  },
);

useShortcut(
  {
    key: 's',
    mod: true,
    shift: false,
    label: `${page}.shortcuts.save`,
    inFields: true,
  },
  () => {
    void save();
  },
);

// Unsaved changes hold the way out until the person says to leave without them.
const leavingTo = ref<string | null>(null);
let leaveAnyway = false;

onBeforeRouteLeave((to) => {
  if (leaveAnyway || !dirty.value)
    return true;

  leavingTo.value = to.fullPath;

  return false;
});

function leave(): void {
  const to = leavingTo.value;

  leaveAnyway = true;
  leavingTo.value = null;

  if (to) {
    void router.push(to);
  }
}

// A deleted pipeline has nothing left to save, so its unsaved edits do not hold the way out.
function leaveDeleted(): void {
  leaveAnyway = true;
  void router.push({ name: 'dashboard-pipelines' });
}

const leaveOpen = computed<boolean>({
  get: () => leavingTo.value !== null,
  set: (open: boolean) => {
    if (!open) {
      leavingTo.value = null;
    }
  },
});
</script>

<template>
  <PageHeader
    :title="pipeline.data.value?.name ?? $t('dashboard.pipelines.title')"
    :crumb="$t('dashboard.pipelines.title')"
    :back="{ name: 'dashboard-pipelines' }"
    :back-label="$t('dashboard.pipelines.back')"
  >
    <template v-if="pipeline.data.value" #title>
      <RenameControl
        :name="pipeline.data.value.name"
        :can-write="canWrite"
        :save="(name: string) => saving.mutateAsync({ id: pipeline.data.value!.id, name })"
      />
    </template>
    <template v-if="pipeline.data.value && !pipeline.data.value.isEnabled" #status>
      <StatusBadge tone="off" :label="$t('dashboard.pipelines.workbench.off')" />
    </template>
    <!-- The editing controls act on the steps, so they sit in the bar beside the tabs, not in the title row. -->
    <template #bar>
      <Button
        v-if="access.can('pipelines:read')"
        data-workbench-runs
        type="button"
        variant="ghost"
        size="sm"
        :aria-pressed="runsOpen"
        @click="runsOpen = !runsOpen"
      >
        <ClockBackward aria-hidden="true" />
        {{ $t(`${page}.views.runs`) }}
      </Button>
      <span
        v-if="canWrite"
        data-workbench-controls
        class="ml-auto flex min-w-0 flex-wrap items-center justify-end gap-1"
      >
        <Button
          data-workbench-undo
          type="button"
          variant="ghost"
          size="icon-sm"
          :disabled-reason="draft.canUndo.value ? undefined : $t('common.off.nothingToUndo')"
          :aria-label="$t('dashboard.pipelines.workbench.undo')"
          :title="$t('dashboard.pipelines.workbench.undo')"
          @click="draft.undo()"
        >
          <Undo aria-hidden="true" />
        </Button>
        <Button
          data-workbench-redo
          type="button"
          variant="ghost"
          size="icon-sm"
          :disabled-reason="draft.canRedo.value ? undefined : $t('common.off.nothingToRedo')"
          :aria-label="$t('dashboard.pipelines.workbench.redo')"
          :title="$t('dashboard.pipelines.workbench.redo')"
          @click="draft.redo()"
        >
          <Redo aria-hidden="true" />
        </Button>
        <SegmentedControl
          v-if="canWrite"
          v-model="runMode"
          data-run-mode
          :label="$t(`${page}.run.mode.label`)"
          :options="modeOptions"
          :disabled="testing.isPending.value"
        />
        <TestRunInput ref="testRunInputs"
                      v-model="runInput"
                      v-model:inputs="runValues"
                      :definitions="inputDraft"
                      @confirm="continueRun"
        />
        <!-- A live run has real effects, so its button takes the destructive variant, never the accent. -->
        <Button
          data-workbench-test
          type="button"
          :variant="runMode === 'live' ? 'destructive' : 'outline'"
          size="sm"
          :loading="testing.isPending.value"
          :disabled-reason="runOff"
          @click="toggleRun"
        >
          <Play aria-hidden="true" />
          {{ testLabel }}
        </Button>
        <span data-unsaved role="status" class="text-sm text-muted-foreground empty:hidden">{{
          dirty ? $t('saveBar.unsaved') : ''
        }}</span>
        <Button
          data-workbench-save
          type="button"
          size="sm"
          :variant="dirty ? 'default' : 'outline'"
          :loading="saving.isPending.value"
          :disabled-reason="saveOff({ writable: canWrite, dirty })"
          @click="save"
        >
          {{ $t("saveBar.save") }}
        </Button>
      </span>
    </template>
  </PageHeader>
  <div data-page-body class="flex min-h-0 flex-1 gap-3 p-6 max-md:py-0">
    <SidePanel
      v-if="canWrite"
      v-model:open="paletteOpen"
      side="left"
      :pinned="paletteBeside"
      :label="$t('dashboard.pipelines.workbench.palette.label')"
    >
      <StepPalette
        ref="palette"
        class="xl:w-64"
        :actions="catalog.data.value?.actions ?? []"
        :read-only="!canWrite"
        :target="target?.label ?? null"
        :search-key="false"
        @action="addAction"
        @block="addBlock"
        @release="target = null"
      />
    </SidePanel>
    <PanelCard
      v-if="access.can('pipelines:read')"
      class="min-w-0 flex-1"
      :title="$t('dashboard.pipelines.workbench.steps', { count: stepCount })"
      :state="state"
      :error-text="$t('dashboard.pipelines.workbench.error')"
      :error="pipeline.error.value"
      @retry="pipeline.refetch()"
    >
      <!-- Like every editor: the Enabled switch in the card header, Delete apart at the bottom. -->
      <template #actions>
        <span v-if="summary" data-run-summary class="flex flex-wrap items-center justify-end gap-2">
          <StatusBadge
            :tone="summary.failed > 0 ? 'bad' : 'ok'"
            :label="$t(`${page}.run.summary`, { number: runCount, count: summary.ran })"
            class="text-xs"
          />
          <Button
            v-if="canWrite"
            data-run-again
            type="button"
            variant="ghost"
            size="sm"
            :loading="testing.isPending.value"
            @click="startRun"
          >
            <Play aria-hidden="true" />
            {{ $t(`${page}.run.again`) }}
          </Button>
        </span>
        <PipelinePowerSwitch
          v-if="pipeline.data.value"
          :channel-id="channelId"
          :pipeline="pipeline.data.value"
          :can-write="canWrite"
        />
      </template>
      <div data-workbench-canvas class="mx-auto flex w-full max-w-3xl flex-col gap-3 p-4">
        <!-- One primary action (Restore); Discard is outline. The banner is a tinted card, not accent-filled. -->
        <InlineNotice v-if="canWrite && stored.stored.value" tone="info" data-draft-banner>
          <i18n-t keypath="dashboard.pipelines.workbench.draft.message" scope="global">
            <template #time>
              <DateTime :value="stored.stored.value.savedAt" variant="dateTime" />
            </template>
          </i18n-t>
          <span v-if="stored.stale.value" data-draft-stale class="block text-muted-foreground">
            {{ $t('dashboard.pipelines.workbench.draft.stale') }}
          </span>
          <template #action>
            <Button data-draft-discard
                    type="button"
                    variant="outline"
                    size="sm"
                    @click="stored.discard()"
            >
              {{ $t('dashboard.pipelines.workbench.draft.discard') }}
            </Button>
            <Button data-draft-restore type="button" size="sm" @click="restoreDraft">
              {{ $t('dashboard.pipelines.workbench.draft.restore') }}
            </Button>
          </template>
        </InlineNotice>
        <!-- One primary action (Keep mine, the safe choice); Load theirs is outline and stays undoable. -->
        <InlineNotice v-if="canWrite && draft.theirs.value" tone="warning" data-theirs-banner>
          {{ $t('dashboard.pipelines.workbench.theirs.message') }}
          <template #action>
            <Button data-theirs-load
                    type="button"
                    variant="outline"
                    size="sm"
                    @click="draft.loadTheirs()"
            >
              {{ $t('dashboard.pipelines.workbench.theirs.loadTheirs') }}
            </Button>
            <Button data-theirs-keep type="button" size="sm" @click="draft.keepMine()">
              {{ $t('dashboard.pipelines.workbench.theirs.keepMine') }}
            </Button>
          </template>
        </InlineNotice>
        <InlineNotice v-if="liveError" tone="error" data-live-error>
          {{ liveError }}
        </InlineNotice>
        <LiveRunResult v-if="lastRun?.mode === 'live'" :run="lastRun" />
        <PipelineInputsEditor v-model="inputDraft" :read-only="!canWrite" />
        <div class="flex flex-wrap items-center justify-between gap-2">
          <p
            data-workbench-start
            class="flex w-fit items-center gap-2 rounded-full border bg-muted px-3 py-1.5 text-sm"
          >
            <Lightning class="size-4 shrink-0" aria-hidden="true" />
            {{ starts }}
          </p>
          <Button
            v-if="tree.length > 0"
            data-workbench-fold-all
            type="button"
            variant="ghost"
            size="sm"
            :aria-pressed="foldAll"
            @click="foldAll = !foldAll"
          >
            {{ foldAllLabel }}
          </Button>
        </div>
        <ol
          v-if="tree.length > 0"
          v-lane-drag="{ parentId: null, branch: null, enabled: canWrite, onMove: moveTo }"
          class="flex flex-col gap-2"
        >
          <template v-for="node in tree" :key="node.key">
            <InsertPoint
              v-if="canWrite"
              :data-insert-before="node.step.id"
              :number="node.number"
              @insert="insertBefore(node)"
            />
            <StepCard
              :node="node"
              :selected-key="selectedKey"
              :descriptors="descriptors"
              :read-only="!canWrite"
              :marks="marks"
              @select="pick"
              @add-to="addTo"
              @add-path="addPath"
              @remove-path="removePath"
              @move="moveTo"
              @nudge="nudge"
            />
          </template>
        </ol>
        <p v-else class="text-sm text-muted-foreground">
          {{ $t("dashboard.pipelines.workbench.empty") }}
        </p>
        <PipelineSummary :tree="tree" :sources="sources" />
        <!-- Tells a screen reader where a keyboard move put the step. -->
        <p data-move-announcer class="sr-only" role="status" aria-live="polite">{{ moved }}</p>
        <Button
          v-if="canWrite"
          data-workbench-add
          type="button"
          variant="outline"
          size="sm"
          class="w-fit"
          @click="openPalette"
        >
          <Add aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.palette.addEnd") }}
        </Button>
        <p class="flex w-fit items-center gap-2 rounded-full border bg-muted px-3 py-1.5 text-sm">
          <Flag class="size-4 shrink-0" aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.end") }}
        </p>
      </div>
      <template v-if="pipeline.data.value" #footer>
        <PipelineDeleteButton
          :channel-id="channelId"
          :pipeline="pipeline.data.value"
          :can-write="canWrite"
          :sources="sources"
          @deleted="leaveDeleted"
        />
      </template>
    </PanelCard>
    <SidePanel
      v-model:open="inspecting"
      :label="$t('dashboard.pipelines.workbench.inspector.label')"
    >
      <StepInspector
        v-if="selected"
        :step="selected.step"
        :number="selected.number"
        :descriptor="descriptors.get(selected.step.action.type)"
        :read-only="!canWrite"
        :earlier="earlier"
        :variables="variables"
        :sibling-weights="pathWeights(tree, selected.step.id)"
        :sibling-position="pathPosition(tree, selected.step.id)"
        :tested="stepTested"
        :testing="stepTesting"
        @test="testStep"
        :can-paste="draft.copied.value"
        @duplicate="duplicate"
        @copy="copy"
        @paste="paste"
        @remove="remove"
        @patch="patch"
      />
    </SidePanel>
    <!-- Holds the details column while no step is open, so opening one never moves the steps. -->
    <aside
      v-if="wide && !inspecting && !runsOpen"
      data-step-inspector-empty
      class="flex w-120 flex-none flex-col *:flex-1"
    >
      <PanelCard :title="$t('dashboard.pipelines.workbench.inspector.label')" pad>
        <p class="text-sm text-muted-foreground">
          {{ $t("dashboard.pipelines.workbench.inspector.pick") }}
        </p>
      </PanelCard>
    </aside>
    <SidePanel
      v-if="access.can('pipelines:read')"
      v-model:open="runsOpen"
      :label="$t(`${page}.runs.title`)"
    >
      <RunsPanel :channel-id="channelId" :pipeline-id="id" />
    </SidePanel>
  </div>
  <LiveRunConfirm
    v-if="canWrite"
    v-model:open="liveOpen"
    :steps="draft.steps.value"
    :descriptors="descriptors"
    @confirm="testRun"
  />
  <ConfirmDialog
    v-model:open="leaveOpen"
    :title="$t('dashboard.pipelines.workbench.leave.title')"
    :description="$t('dashboard.pipelines.workbench.leave.description')"
    :action="$t('dashboard.pipelines.workbench.leave.action')"
    @confirm="leave"
  />
</template>
