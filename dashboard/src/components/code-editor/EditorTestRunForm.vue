<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What a test run runs with: an event by its name, the role it runs as and, for a chat command, the words after it.
// The event brings its own realistic values, so a run needs nothing typed; "Change the values" holds a field for each
// (owner 2026-12-06: "i want this to be easier and less prone to error").
import { computed, ref } from 'vue';
import ChevronDown from '~icons/nnz/chevron-down';
import PlayIcon from '~icons/nnz/play';
import { testRunRoles } from '@/api/vocabulary';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import type { EditorVariables, TestTrigger } from '@/composables/useEditorBridge';
import type { ScriptInputs } from './script-inputs';
import { COMMAND_TRIGGER, testEventFields } from './test-event';
import TestEventFields from './TestEventFields.vue';
import TestEventPicker from './TestEventPicker.vue';

const props = defineProps<{
  triggers: readonly TestTrigger[];
  // What the code in the editor asks its trigger for.
  inputs: ScriptInputs;
  running: boolean;
}>();

const emit = defineEmits<{ run: [] }>();

const trigger = defineModel<string | null>('trigger', { required: true });
const role = defineModel<string>('role', { required: true });
const variables = defineModel<EditorVariables>('variables', { required: true });
const args = defineModel<string>('args', { required: true });

const valuesOpen = ref<boolean>(false);

// Another event starts from its own values: a change made to the last one does not carry over.
const pickedTrigger = computed<string | null>({
  get: () => trigger.value,
  set: (picked) => {
    trigger.value = picked;
    variables.value = {};
  },
});

const sample = computed<TestTrigger | null>(() =>
  props.triggers.find((item) => item.id === trigger.value) ?? null);
const hasFields = computed<boolean>(() =>
  testEventFields(sample.value, props.inputs.variables).length > 0);
const takesWords = computed<boolean>(() =>
  trigger.value === COMMAND_TRIGGER || (trigger.value === null && props.inputs.usesArgs));
</script>

<template>
  <form class="flex flex-col gap-3" data-test-run-form @submit.prevent="emit('run')">
    <Field v-if="triggers.length > 0">
      <FieldLabel for="test-run-trigger">{{ $t('codeEditor.testRun.event') }}</FieldLabel>
      <TestEventPicker
        id="test-run-trigger"
        v-model="pickedTrigger"
        :triggers="triggers"
        data-test-run-trigger
      />
    </Field>
    <Field v-if="takesWords">
      <FieldLabel for="test-run-args">{{ $t('codeEditor.testRun.words') }}</FieldLabel>
      <Input
        id="test-run-args"
        v-model="args"
        :placeholder="$t('codeEditor.testRun.wordsExample')"
        data-test-run-args
      />
    </Field>
    <Field>
      <FieldLabel for="test-run-role">{{ $t('codeEditor.testRun.role') }}</FieldLabel>
      <Select v-model="role">
        <SelectTrigger id="test-run-role" class="w-full" data-test-run-role>
          <SelectValue />
        </SelectTrigger>
        <SelectContent position="popper">
          <SelectGroup>
            <SelectItem v-for="token in testRunRoles" :key="token" :value="token">
              {{ $t(`codeEditor.testRun.roles.${token}`) }}
            </SelectItem>
          </SelectGroup>
        </SelectContent>
      </Select>
    </Field>
    <Collapsible v-if="hasFields" v-model:open="valuesOpen">
      <CollapsibleTrigger as-child>
        <Button
          type="button"
          variant="ghost"
          size="sm"
          class="group w-full justify-between"
          data-test-run-values
        >
          {{ $t('codeEditor.testRun.values') }}
          <ChevronDown
            class="transition-transform group-data-[state=open]:rotate-180 motion-reduce:transition-none"
            aria-hidden="true"
          />
        </Button>
      </CollapsibleTrigger>
      <CollapsibleContent class="flex flex-col gap-3 pt-2">
        <TestEventFields v-model="variables" :trigger="sample" :reads="inputs.variables" />
      </CollapsibleContent>
    </Collapsible>
    <Button type="submit" variant="secondary" :disabled="running" data-test-run-start>
      <PlayIcon aria-hidden="true" />
      {{ running ? $t('codeEditor.labels.running') : $t('codeEditor.labels.runTest') }}
    </Button>
  </form>
</template>
