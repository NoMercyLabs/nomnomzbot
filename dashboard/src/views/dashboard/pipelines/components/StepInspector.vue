<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonValue } from '@/lib/json';
// The picked step in detail (5-workbench.html:344-379): Settings edits every field the bot's catalog gives the
// action, or the block's own settings; In plain words says what the step does from the same facts. Each edit,
// Duplicate and Remove change the draft; a role that cannot change pipelines sees them locked.
import ChevronDown from '~icons/nnz/chevron-down';
import FileCopy from '~icons/nnz/file-copy';
import Play from '~icons/nnz/play';
import Trash from '~icons/nnz/trash';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import type {
  PipelineActionDescriptor,
  PipelineCheckGroup,
  PipelineStep,
  PipelineTestRun,
} from '@/api/pipelines';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { FieldGroup } from '@/components/ui/field';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useLocalizedText } from '@/composables/useLocalizedText';

import CheckEditor from './CheckEditor.vue';
import { checkOf, emptyCheck, hasRules } from './checkRules';
import type { EarlierText } from './stepChain';
import type { StepPatch } from './stepEdits';
import StepField from './StepField.vue';
import { actionRows, blockRows, choiceContext, type FieldRow, stepProblems } from './stepFields';
import StepFields from './StepFields.vue';
import { isLaneHead } from './stepTree';
import { conditionSentence, stepSentence, stepTitle } from './stepWords';

const props = defineProps<{
  step: PipelineStep;
  number: string;
  descriptor: PipelineActionDescriptor | undefined;
  readOnly: boolean;
  earlier?: EarlierText[];
  variables?: string[];
  // The weights of all paths of the random branch a path belongs to; they give its chance.
  siblingWeights?: number[];
  // The place of this path among them, so equal weights still give percents that add up to 100.
  siblingPosition?: number;
  // What the last test of this one step did, and whether one is running now.
  tested?: PipelineTestRun | null;
  testing?: boolean;
  canPaste?: boolean;
}>();

const emit = defineEmits<{
  test: [];
  duplicate: [];
  copy: [];
  paste: [];
  remove: [];
  patch: [patch: StepPatch];
}>();

const { t, te } = useI18n();
const text = useLocalizedText();
const page = 'dashboard.pipelines.workbench';

const tab = ref('settings');

const earlierOptions = computed(() =>
  (props.earlier ?? []).map((item) =>
    ({
      key: item.key,
      text: item.text,
      label: t(`${page}.inspector.earlier.from`, {
        number: item.number,
        title: stepTitle(item.step, { t, te }),
      }),
    })));

watch(
  () => props.step.id,
  () => {
    tab.value = 'settings';
  },
);

const title = computed(() => stepTitle(props.step, { t, te }));

const fields = computed(() =>
  props.step.block_kind === null
    ? actionRows(props.step, props.descriptor, {
        t,
        te,
        text,
      })
    : blockRows(props.step, { t, te }, props.siblingWeights, props.siblingPosition),
);

const context = computed(() =>
  choiceContext(fields.value));

const problems = computed(() =>
  stepProblems(props.step, props.descriptor, { t, te }));

const keepGoing = computed<FieldRow>(() => ({
  name: 'continue_on_error',
  label: t(`${page}.inspector.keepGoing`),
  kind: 'boolean',
  control: 'switch',
  value: props.step.continue_on_error,
  help: t(`${page}.inspector.keepGoingHelp`),
  choices: [],
  required: false,
  templated: false,
  target: 'step',
}));

// A plain step, an If, and a loop that repeats while its check holds run on a check.
const takesCheck = computed(() =>
  props.step.block_kind === null ||
  props.step.block_kind === 'if' ||
  (props.step.block_kind === 'loop' && props.step.block_config?.mode === 'while'));

// Stopping at a match needs a check with a rule: without one the step always runs and there is nothing to match.
const stopOnMatch = computed<FieldRow>(() => {
  const hasCondition = hasRules(props.step.condition);

  return {
    name: 'stop_on_match',
    label: t(`${page}.inspector.stopOnMatch`),
    kind: 'boolean',
    control: 'switch',
    value: props.step.stop_on_match,
    help: hasCondition
      ? t(`${page}.inspector.stopOnMatchHelp`)
      : t(`${page}.inspector.stopOnMatchNeedsCondition`),
    choices: [],
    required: false,
    templated: false,
    target: 'step',
    disabled: !hasCondition,
  };
});

function changeFields(row: FieldRow, written: Record<string, JsonValue | undefined>): void {
  emit('patch', { [row.target]: written });
}

// The two switches of the step itself.
function change(row: FieldRow, value: JsonValue | undefined): void {
  emit('patch', row.name === 'stop_on_match'
    ? { stop_on_match: value === true }
    : { continue_on_error: value === true });
}

function changeCheck(check: PipelineCheckGroup): void {
  emit('patch', { condition: check });
}

const declares = computed(() =>
  (props.descriptor?.fields ?? []).some((field) => field.declaresVariable),
);

const condition = computed(() =>
  props.step.condition
    ? conditionSentence(props.step.condition, { t, te })
    : t(`${page}.inspector.always`),
);

const plainOnError = computed(() =>
  props.step.continue_on_error
    ? t(`${page}.inspector.plainGoesOn`)
    : t(`${page}.inspector.plainStops`),
);

const sentence = computed(() => stepSentence(props.descriptor, text));

// A step on its own leaves one trace row: what it would do, or why it failed.
const testRow = computed(() =>
  props.tested?.trace?.[0]);
</script>

<template>
  <PanelCard
    data-step-inspector
    :title="title"
    :description="$t('dashboard.pipelines.workbench.inspector.number', { number })"
    pad
    class="h-full"
  >
    <Tabs v-model="tab" class="flex min-h-0 flex-1 flex-col">
      <TabsList class="w-full">
        <TabsTrigger value="settings" data-inspector-tab="settings">
          {{ $t("dashboard.pipelines.workbench.inspector.settings") }}
        </TabsTrigger>
        <TabsTrigger value="plain" data-inspector-tab="plain">
          {{ $t("dashboard.pipelines.workbench.inspector.plain") }}
        </TabsTrigger>
      </TabsList>
      <TabsContent
        value="settings"
        class="-mx-1 flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-1 pt-2 pb-1"
      >
        <ReadOnlyScope :read-only="readOnly" :reason="$t('dashboard.pipelines.noWrite')">
          <FieldGroup data-inspector-fields class="gap-4">
            <StepFields
              :rows="fields"
              :key-prefix="`${step.id}`"
              :context="context"
              :earlier="earlierOptions"
              :variables="variables ?? []"
              :problems="problems"
              @change="changeFields"
            />
            <p v-if="fields.length === 0 && !takesCheck" class="text-sm text-muted-foreground">
              {{ $t("dashboard.pipelines.workbench.inspector.noFields") }}
            </p>
            <!-- The bot reads both switches on a plain step only, so a block offers neither. -->
            <StepField
              v-if="!step.block_kind"
              :key="`${step.id}:keep-going`"
              :row="keepGoing"
              @change="change(keepGoing, $event)"
            />
            <section v-if="takesCheck" data-step-check class="flex flex-col gap-2">
              <h3 class="text-sm font-medium">
                {{ $t("dashboard.pipelines.workbench.inspector.condition") }}
              </h3>
              <CheckEditor
                v-if="step.condition"
                :check="checkOf(step.condition)"
                :variables="variables ?? []"
                @change="changeCheck"
              />
              <Button
                v-else
                data-check-start
                type="button"
                variant="outline"
                size="sm"
                class="self-start"
                @click="changeCheck(emptyCheck())"
              >
                {{ $t("dashboard.pipelines.workbench.check.start") }}
              </Button>
            </section>
            <StepField
              v-if="!step.block_kind"
              :key="`${step.id}:stop-on-match`"
              :row="stopOnMatch"
              @change="change(stopOnMatch, $event)"
            />
          </FieldGroup>
        </ReadOnlyScope>
        <Collapsible v-if="step.block_kind" data-block-help class="text-sm">
          <CollapsibleTrigger class="group flex items-center gap-1 font-medium">
            {{ $t("dashboard.pipelines.workbench.inspector.blockHelpTitle") }}
            <ChevronDown class="size-4 transition-transform group-data-[state=open]:rotate-180" />
          </CollapsibleTrigger>
          <CollapsibleContent class="flex flex-col gap-1 pt-1 text-muted-foreground">
            <p data-block-help-what>
              {{ $t(`dashboard.pipelines.workbench.inspector.blockHelp.${step.block_kind}.what`) }}
            </p>
            <p data-block-help-example>
              {{ $t(`dashboard.pipelines.workbench.inspector.blockHelp.${step.block_kind}.example`) }}
            </p>
          </CollapsibleContent>
        </Collapsible>
        <InlineNotice
          v-if="tested"
          data-step-test-result
          :tone="testRow?.error ? 'error' : 'info'"
        >
          <span class="block font-medium">{{ $t("dashboard.pipelines.workbench.inspector.testResult") }}</span>
          <span v-if="testRow?.error" class="block">{{ testRow.error }}</span>
          <span v-else-if="testRow?.output" class="block">{{ testRow.output }}</span>
          <span v-else class="block">{{ $t("dashboard.pipelines.workbench.inspector.testNoOutput") }}</span>
        </InlineNotice>
      </TabsContent>
      <TabsContent value="plain" data-inspector-plain class="flex flex-col gap-2 pt-2 text-sm">
        <p v-if="sentence">{{ sentence }}</p>
        <p>{{ condition }}</p>
        <p v-if="!step.block_kind">{{ plainOnError }}</p>
        <p v-if="declares" class="text-muted-foreground">
          {{ $t("dashboard.pipelines.workbench.inspector.declares") }}
        </p>
      </TabsContent>
    </Tabs>
    <!-- A case or path is added and removed on its lanes; testing, copying or moving it alone means nothing. -->
    <template v-if="!readOnly && !isLaneHead(step)" #footer>
      <ReadOnlyScope
        :read-only="readOnly"
        :reason="$t('dashboard.pipelines.noWrite')"
        class="flex flex-wrap gap-2"
      >
        <Button
          data-step-test
          type="button"
          variant="outline"
          size="sm"
          :loading="testing"
          @click="$emit('test')"
        >
          <Play aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.inspector.test") }}
        </Button>
        <Button
          data-step-duplicate
          type="button"
          variant="outline"
          size="sm"
          @click="$emit('duplicate')"
        >
          <FileCopy aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.inspector.duplicate") }}
        </Button>
        <Button
          data-step-copy
          type="button"
          variant="outline"
          size="sm"
          @click="$emit('copy')"
        >
          {{ $t("dashboard.pipelines.workbench.inspector.copy") }}
        </Button>
        <Button
          data-step-paste
          type="button"
          variant="outline"
          size="sm"
          :disabled-reason="canPaste ? undefined : $t('common.off.copyStep')"
          @click="$emit('paste')"
        >
          {{ $t("dashboard.pipelines.workbench.inspector.paste") }}
        </Button>
        <Button data-step-remove
                type="button"
                variant="outline"
                size="sm"
                @click="$emit('remove')"
        >
          <Trash aria-hidden="true" />
          {{ $t("dashboard.pipelines.workbench.inspector.remove") }}
        </Button>
      </ReadOnlyScope>
    </template>
  </PanelCard>
</template>
