<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What a test run runs with: the trigger sample, the role it runs as, the variables and the arguments
// (server editor.js fillTestRunPickers). Picking a trigger fills the variables with its sample; edits after win.
import { computed } from 'vue';
import PlayIcon from '~icons/nnz/play';
import { testRunRoles } from '@/api/vocabulary';
import { Button } from '@/components/ui/button';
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
import { Textarea } from '@/components/ui/textarea';
import type { TestTrigger } from '@/composables/useEditorBridge';
import { variablesText } from './test-run-request';

const props = defineProps<{
  triggers: readonly TestTrigger[];
  running: boolean;
}>();

const emit = defineEmits<{ run: [] }>();

const trigger = defineModel<string | null>('trigger', { required: true });
const role = defineModel<string>('role', { required: true });
const variables = defineModel<string>('variables', { required: true });
const args = defineModel<string>('args', { required: true });

// A select item cannot hold an empty value, so "no trigger" has its own token.
const MANUAL = '__manual';

const pickedTrigger = computed({
  get: () => trigger.value ?? MANUAL,
  set: (picked: string) => {
    const sample = props.triggers.find((item) => item.id === picked);

    trigger.value = sample?.id ?? null;

    variables.value = sample
      ? variablesText(sample.variables)
      : '';
  },
});
</script>

<template>
  <form class="flex flex-col gap-3" data-test-run-form @submit.prevent="emit('run')">
    <Field v-if="triggers.length > 0">
      <FieldLabel for="test-run-trigger">{{ $t('codeEditor.testRun.trigger') }}</FieldLabel>
      <Select v-model="pickedTrigger">
        <SelectTrigger id="test-run-trigger" class="w-full" data-test-run-trigger>
          <SelectValue />
        </SelectTrigger>
        <SelectContent position="popper">
          <SelectGroup>
            <SelectItem :value="MANUAL">{{ $t('codeEditor.testRun.manual') }}</SelectItem>
            <SelectItem v-for="item in triggers" :key="item.id" :value="item.id">
              {{ item.label }}
            </SelectItem>
          </SelectGroup>
        </SelectContent>
      </Select>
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
    <Field>
      <FieldLabel for="test-run-variables">{{ $t('codeEditor.labels.testRunVariables') }}</FieldLabel>
      <Textarea id="test-run-variables"
                v-model="variables"
                class="font-mono"
                rows="4"
                data-test-run-variables
      />
    </Field>
    <Field>
      <FieldLabel for="test-run-args">{{ $t('codeEditor.labels.testRunArguments') }}</FieldLabel>
      <Input id="test-run-args" v-model="args" data-test-run-args />
    </Field>
    <Button type="submit" variant="secondary" :disabled="running" data-test-run-start>
      <PlayIcon aria-hidden="true" />
      {{ running ? $t('codeEditor.labels.running') : $t('codeEditor.labels.runTest') }}
    </Button>
  </form>
</template>
