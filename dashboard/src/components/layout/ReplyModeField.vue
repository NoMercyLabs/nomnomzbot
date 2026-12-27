<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The reaction section of every responder: one switch between a simple reply and Actions. The simple reply
// is the default slot. Actions shows the whole step palette in place, so any action type is one press away;
// the first pick creates a pipeline with that step, binds it and then shows its steps for editing.
// A link keeps the way to an existing pipeline or command (the shared target picker).
// Every responder gets the same options: no editor passes its own list of kinds. The one exception is a
// responder that stores a pipeline id only (a command): pipelineOnly keeps the link to what it can save.
// An editor with more than one kind of simple reply (text, random) passes them as simpleOptions; they sit in
// the same one switch as Actions.
// An editor that passes none gets Text, Random reply, Code and Actions. Random reply and Code are stored as one
// action target (send_random_message with its lines, run_code with its script), so they read and write the
// target model; the command editor keeps its own fields and passes its own options.
import { useElementSize } from '@vueuse/core';
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useChannelAccess } from '@/api/access';
import {
  useCreatePipeline,
  usePipelineCatalog,
  type PipelineStep,
} from '@/api/pipelines';
import type { ReplyMode } from '@/components/layout/replyMode';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import TargetPicker from '@/components/layout/TargetPicker.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords, schemaWords } from '@/i18n';
import type { PickedTarget, TargetKind } from '@/lib/bindingTarget';
import { errorText } from '@/lib/errors';
import { newId } from '@/lib/id';
import {
  codeScriptTarget,
  flavorOf,
  randomReplyTarget,
  repliesOf,
  scriptIdOf,
  type ReactionFlavor,
} from '@/lib/reactionTarget';
import CodeScriptPicker from '@/views/dashboard/commands/components/CodeScriptPicker.vue';
import RandomReplyDialog from '@/views/dashboard/commands/components/RandomReplyDialog.vue';
import { commandWords, scriptWords } from '@/views/dashboard/commands/words';
import { newAction, newBlock, type AddableBlock } from '@/views/dashboard/pipelines/components/newSteps';
import StepPalette from '@/views/dashboard/pipelines/components/StepPalette.vue';
import { pipelineWords } from '@/views/dashboard/pipelines/components/stepWords';

type Option = { value: string; label: string };

const mode = defineModel<ReplyMode>('mode', { required: true });
const target = defineModel<PickedTarget | null>('target', { default: null });
const simpleKind = defineModel<string>('simpleKind', { default: '' });

// A locked editor shows the setting but lets no one change it.
const props = withDefaults(
  defineProps<{
    disabled?: boolean;
    simpleOptions?: readonly Option[];
    newPipelineName?: string;
    pipelineOnly?: boolean;
  }>(),
  {
    disabled: false,
    simpleOptions: () => [],
    newPipelineName: '',
    pipelineOnly: false,
  },
);

const FULL = 'full';
const ALL_KINDS = ['command', 'pipeline', 'action'] as const satisfies readonly TargetKind[];
const PIPELINE_KINDS = ['pipeline'] as const satisfies readonly TargetKind[];
const kinds = computed(() =>
  props.pipelineOnly
    ? PIPELINE_KINDS
    : ALL_KINDS);

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const catalog = usePipelineCatalog(channelId);
const create = useCreatePipeline(channelId);
const access = useChannelAccess(channelId);
const locked = computed<boolean>(() => props.disabled || !access.can('pipelines:write'));

// The palette titles are words of the pipelines pages; a form elsewhere loads them itself. The translation
// lookup does not notify a computed, so the words arriving flips this flag.
const wordsReady = ref(false);

void Promise.all([
  ensureWords(pipelineWords),
  ensureWords(schemaWords),
  ensureWords(commandWords),
  ensureWords(scriptWords),
]).then(() => {
  wordsReady.value = true;
});

// Every mode keeps the tallest height any mode has had (text, random reply, pipeline), so a switch never
// moves what sits below (owner 2026-10-17: "its a huge layout shift").
const simpleBox = useTemplateRef<HTMLElement>('simpleBox');
const { height: simpleHeight } = useElementSize(simpleBox, undefined, { box: 'border-box' });
const reservedHeight = ref(0);

watch(simpleHeight, (height: number): void => {
  reservedHeight.value = Math.max(reservedHeight.value, height);
});

// A field without its own list offers the four options itself; the labels are the words of the commands page.
const ownList = computed<boolean>(() => props.simpleOptions.length > 0);
const flavor = computed<ReactionFlavor>(() =>
  ownList.value
    ? flavorOf(mode.value, null)
    : flavorOf(mode.value, target.value));
const simple = computed<readonly Option[]>(() => {
  if (ownList.value)
    return props.simpleOptions;

  // The words arrive with ensureWords, which does not notify a computed; the flag does.
  return wordsReady.value
    ? [
        { value: 'simple', label: t('dashboard.commands.editor.typeText') },
        { value: 'random', label: t('dashboard.commands.editor.typeRandomReply') },
        { value: 'code', label: t('dashboard.commands.editor.typeCode') },
      ]
    : [];
});
const options = computed<Option[]>(() => [
  ...simple.value,
  { value: FULL, label: t('common.replyMode.full') },
]);

// Random reply, Code and Actions share the one target. What a type held stays here when the person picks another
// type, so going back shows the same lines, script or pipeline.
const kept = new Map<string, PickedTarget | null>();
let own = JSON.stringify(target.value);

function bind(next: PickedTarget | null): void {
  own = JSON.stringify(next);
  target.value = next;
}

// A target set from outside (Discard, another row) makes what was kept stale, and so does another channel.
watch(() => JSON.stringify(target.value), (current) => {
  if (current === own) return;

  own = current;
  kept.clear();
});

watch(channelId, () => {
  kept.clear();
});

function emptyTarget(value: string): PickedTarget | null {
  if (value === 'random')
    return randomReplyTarget([]);

  return value === 'code'
    ? codeScriptTarget('')
    : null;
}

// Text keeps its words in the slot, so it leaves the target alone; the type already shown keeps its settings.
function pickFlavor(value: string): void {
  const held = flavorOf('full', target.value);

  if (value === 'simple' || value === held) return;

  kept.set(held, target.value);
  bind(kept.get(value) ?? emptyTarget(value));
}

const choice = computed<string>({
  get: () => {
    if (ownList.value)
      return mode.value === 'full'
        ? FULL
        : simpleKind.value;

    return flavor.value === 'full'
      ? FULL
      : flavor.value;
  },
  set: (value: string): void => {
    if (ownList.value) {
      mode.value = value === FULL
        ? 'full'
        : 'simple';

      if (value !== FULL) {
        simpleKind.value = value;
      }

      return;
    }

    pickFlavor(value);

    mode.value = value === 'simple'
      ? 'simple'
      : 'full';
  },
});

// Random reply: the lines live in the target; the list dialog edits a copy and puts it back on Use.
const repliesOpen = ref(false);
const replies = computed<string[]>({
  get: () => {
    const lines = repliesOf(target.value);

    return lines.length > 0
      ? lines
      : [''];
  },
  set: (lines: string[]): void => {
    bind(randomReplyTarget(lines.filter((line): boolean => line.trim() !== '')));
  },
});
const replyCount = computed<number>(() => repliesOf(target.value).length);
const scriptId = computed<string>({
  get: () => scriptIdOf(target.value),
  set: (id: string): void => {
    bind(codeScriptTarget(id));
  },
});

// The pipeline selector leads Actions (owner 2026-12-06: "we definitely need the pipeline selector. It has been
// there since the beginning"). The step palette is the quiet second way: the first action (or block) a person
// picks there makes the pipeline: it is created with that step in one call, so a refusal leaves none, and bound.
const starting = ref(false);
const building = ref(false);
const showPalette = computed<boolean>(() => target.value === null && building.value);

async function start(make: (mint: () => string) => PipelineStep[]): Promise<void> {
  starting.value = true;

  try {
    const made = await create.mutateAsync({
      name: props.newPipelineName || t('common.replyMode.newName'),
      steps: make(newId),
    });

    bind({ kind: 'pipeline', id: made.id });
  } catch (error: unknown) {
    toast.error(error instanceof Error
      ? errorText(error, t)
      : t('common.replyMode.createFailed'));
  } finally {
    starting.value = false;
  }
}

function startWithAction(type: string): Promise<void> {
  return start((mint) => newAction(type, mint));
}

function startWithBlock(kind: AddableBlock): Promise<void> {
  return start((mint) => newBlock(kind, mint));
}
</script>

<template>
  <div data-reply-mode class="grid grid-cols-1 gap-3">
    <h3 data-reply-mode-heading class="text-sm font-semibold">{{ $t('common.replyMode.label') }}</h3>
    <SegmentedControl
      v-model="choice"
      :label="$t('common.replyMode.label')"
      :options="options"
      :disabled="disabled"
    />

    <div
      v-if="mode === 'simple'"
      ref="simpleBox"
      data-reply-simple
      class="grid grid-cols-1 content-start gap-3"
      :style="{ minHeight: `${reservedHeight}px` }"
    >
      <slot />
    </div>

    <Field
      v-else-if="flavor === 'random'"
      data-reply-random
      class="content-start"
      :style="{ minHeight: `${reservedHeight}px` }"
    >
      <FieldLabel>{{ $t('dashboard.commands.editor.randomPanel') }}</FieldLabel>
      <div class="flex items-center gap-3">
        <span class="text-sm text-muted-foreground">{{
          $t('dashboard.commands.editor.replyCount', { count: replyCount })
        }}</span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          :disabled="disabled"
          @click="repliesOpen = true"
        >
          {{ $t('dashboard.commands.editor.editReplies') }}
        </Button>
      </div>
      <RandomReplyDialog
        v-model:open="repliesOpen"
        v-model="replies"
        :sets="[]"
      />
    </Field>

    <div
      v-else-if="flavor === 'code'"
      data-reply-code
      class="grid grid-cols-1 content-start"
      :style="{ minHeight: `${reservedHeight}px` }"
    >
      <!-- Drawn before its words arrive, the picker would keep showing their keys. -->
      <CodeScriptPicker v-if="wordsReady" v-model="scriptId" />
    </div>

    <Field
      v-else
      data-reply-pipeline
      class="content-start"
      :style="{ minHeight: `${reservedHeight}px` }"
    >
      <!-- Once a thing is picked the switch above already says "Actions"; the label stays for screen readers. -->
      <div class="flex items-center gap-1.5" :class="target !== null && 'sr-only'">
        <FieldLabel>{{ $t('common.replyMode.pipeline') }}</FieldLabel>
        <FieldInfo v-if="target === null">{{ $t('common.replyMode.none') }}</FieldInfo>
      </div>
      <StepPalette
        v-if="showPalette && wordsReady"
        data-reply-palette
        class="h-80"
        :actions="catalog.data.value?.actions ?? []"
        :read-only="locked || starting"
        :target="null"
        @action="startWithAction"
        @block="startWithBlock"
      />
      <TargetPicker
        v-else-if="!showPalette"
        :target="target"
        clearable
        :kinds="kinds"
        :create-name="newPipelineName"
        :disabled="disabled"
        :label="$t('common.replyMode.pipeline')"
        @update:target="bind"
      />
      <!-- The selector is the main path; building the steps here is the quiet way around it. -->
      <Button
        v-if="target === null && !building"
        data-reply-build
        type="button"
        variant="ghost"
        size="sm"
        class="w-fit"
        :disabled="disabled"
        @click="building = true"
      >
        {{ $t('common.replyMode.addActions') }}
      </Button>
      <Button
        v-else-if="target === null"
        data-reply-existing
        type="button"
        variant="ghost"
        size="sm"
        class="w-fit"
        :disabled="disabled"
        @click="building = false"
      >
        {{ $t('common.replyMode.existing') }}
      </Button>
    </Field>
  </div>
</template>
