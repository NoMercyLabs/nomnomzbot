<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one place a surface picks what it runs: a command, a pipeline or one action with its settings (the
// fields come from the bot's catalog, the same form a pipeline step has). It can create an empty pipeline in
// place and clear the choice. A picked pipeline also shows its steps as an editable list in place.
// A refusal from the server and a bound id that is missing from this channel show as one error line.
import Plus from '~icons/nnz/add';
import ChevronDown from '~icons/nnz/chevron-down';
import Cross from '~icons/nnz/cross';
import Route from '~icons/nnz/route';
import Terminal from '~icons/nnz/terminal';
import { computed, inject, ref, type Component } from 'vue';
import { useI18n } from 'vue-i18n';
import { routerKey } from 'vue-router';

import { useCommands } from '@/api/commands';
import {
  useCreatePipeline,
  usePipelineCatalog,
  usePipelines,
  type Pipeline,
} from '@/api/pipelines';
import { Button } from '@/components/ui/button';
import { Field, FieldError } from '@/components/ui/field';
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
  CommandSeparator,
} from '@/components/ui/command';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { ensureWords, schemaWords } from '@/i18n';
import type { ActionParams, PickedTarget, TargetKind } from '@/lib/bindingTarget';
import { errorText } from '@/lib/errors';
import ActionParamsForm from '@/views/dashboard/pipelines/components/ActionParamsForm.vue';
import PipelineStepsInline from '@/views/dashboard/pipelines/components/PipelineStepsInline.vue';
import { actionGroups } from '@/views/dashboard/pipelines/components/stepGroups';
import { actionIcon } from '@/views/dashboard/pipelines/components/stepIcons';
import { actionTitle, pipelineWords } from '@/views/dashboard/pipelines/components/stepWords';

const target = defineModel<PickedTarget | null>('target', { required: true });

const props = withDefaults(
  defineProps<{
    kinds?: readonly TargetKind[];
    clearable?: boolean;
    createName?: string;
    disabled?: boolean;
    error?: string;
    label?: string;
    // The id an outside FieldLabel points at with for=, so a press on that label opens this picker.
    triggerId?: string;
  }>(),
  {
    kinds: () => ['command', 'pipeline'],
    clearable: false,
    createName: '',
    disabled: false,
    error: '',
    label: '',
    triggerId: undefined,
  },
);

const CREATE = '__create';
const NOTHING = '__nothing';

const { t, te } = useI18n();
const text = useLocalizedText();
const { channelId } = useCurrentChannel();
const commands = useCommands(channelId);
const pipelines = usePipelines(channelId);
const catalog = usePipelineCatalog(channelId);
const create = useCreatePipeline(channelId);

const commandRows = computed(() => commands.data.value ?? []);
const pipelineRows = computed(() => pipelines.data.value ?? []);
const actionList = computed(() => catalog.data.value?.actions ?? []);
const showCommands = computed<boolean>(() => props.kinds.includes('command'));
const showPipelines = computed<boolean>(() => props.kinds.includes('pipeline'));
const showActions = computed<boolean>(() => props.kinds.includes('action'));

// The bot names an action's category with a schema label key; a page that never loaded those words would show
// the raw key, so the picker brings them itself, with the words a search finds an action by.
const wordsReady = ref(!props.kinds.includes('action'));

if (!wordsReady.value) {
  void Promise.all([ensureWords(schemaWords), ensureWords(pipelineWords)]).then(() => {
    wordsReady.value = true;
  });
}

const open = ref(false);

const groups = computed(() =>
  wordsReady.value
    ? actionGroups(actionList.value, {
        t,
        te,
        text,
      })
    : []);

const descriptor = computed(() =>
  actionList.value.find((action) =>
    action.type === target.value?.actionType));

const params = computed<ActionParams>({
  get: () => target.value?.params ?? {},
  set: (next: ActionParams): void => {
    if (target.value?.kind === 'action') {
      target.value = { ...target.value, params: next };
    }
  },
});

function valueOf(picked: PickedTarget | null): string {
  if (picked === null)
    return NOTHING;

  return picked.kind === 'action'
    ? `action:${picked.actionType ?? ''}`
    : `${picked.kind}:${picked.id}`;
}

// Whether the name of what is picked can be looked up yet: an action waits for its words, a command or a
// pipeline for its list.
const naming = computed<'ready' | 'loading' | 'failed'>(() => {
  const kind = target.value?.kind;

  if (kind === undefined)
    return 'ready';

  if (kind === 'action') {
    return wordsReady.value
      ? 'ready'
      : 'loading';
  }

  const rows = kind === 'command'
    ? commands
    : pipelines;

  if (rows.data.value !== undefined)
    return 'ready';

  return rows.isError.value
    ? 'failed'
    : 'loading';
});

// The name of what is picked, or nothing when no row of this channel has its id.
const pickedName = computed<string | undefined>(() => {
  const picked = target.value;

  if (picked === null)
    return undefined;

  if (picked.kind === 'action')
    return actionTitle(picked.actionType ?? '', { t, te });

  if (picked.kind === 'command') {
    const row = commandRows.value.find((candidate) => candidate.id === picked.id);

    return row
      ? `!${row.name}`
      : undefined;
  }

  return pipelineRows.value.find((candidate) => candidate.id === picked.id)?.name;
});

// Rows still loading are not proof the id is foreign.
const known = computed<boolean>(() =>
  target.value === null || naming.value !== 'ready' || pickedName.value !== undefined);

// Never the id: it says nothing to a person.
const shown = computed<string>(() => {
  if (target.value === null)
    return '';

  if (naming.value === 'loading')
    return t('common.targetPicker.loading');

  return pickedName.value ?? t('common.targetPicker.unknown');
});

// The icon follows the kind of what is picked: a command, a pipeline, or the category of an action.
const shownIcon = computed<Component | undefined>(() => {
  const picked = target.value;

  if (picked === null)
    return undefined;

  if (picked.kind === 'command')
    return Terminal;

  if (picked.kind === 'pipeline')
    return Route;

  return actionIcon(descriptor.value?.category.key);
});

// Why a new pipeline could not be made, until the next pick.
const createFailure = ref('');

const message = computed<string>(() => {
  if (props.error !== '')
    return props.error;

  if (createFailure.value !== '')
    return createFailure.value;

  if (naming.value === 'failed')
    return t('common.targetPicker.loadFailed');

  return known.value
    ? ''
    : t('common.targetPicker.missing');
});

const selected = computed<string>({
  get: () => valueOf(target.value),
  set: (value: string): void => {
    open.value = false;
    createFailure.value = '';

    if (value === CREATE) {
      void createPipeline();

      return;
    }

    if (value === NOTHING) {
      target.value = null;

      return;
    }

    const split = value.indexOf(':');
    const kind = value.slice(0, split) as TargetKind;
    const rest = value.slice(split + 1);

    // Choosing the action already picked keeps its settings; another action starts with none.
    if (kind === 'action') {
      if (target.value?.actionType !== rest) {
        target.value = {
          kind,
          id: '',
          actionType: rest,
          params: {},
        };
      }

      return;
    }

    target.value = { kind, id: rest };
  },
});

// A plain link that routes through the router when one is installed, so a bare mount still has the href.
const router = inject(routerKey, null);
const editorPath = computed<string>(() => `/app/pipelines/${target.value?.id ?? ''}`);

function openEditor(): void {
  void router?.push(editorPath.value);
}

async function createPipeline(): Promise<void> {
  const name: string = props.createName || t('common.targetPicker.newName');

  try {
    const made: Pipeline = await create.mutateAsync({ name });

    target.value = { kind: 'pipeline', id: made.id };
  } catch (error) {
    createFailure.value = errorText(error, t);
  }
}
</script>

<template>
  <Field data-target-picker class="gap-1.5">
    <div class="flex items-center gap-2">
      <Popover v-model:open="open">
        <PopoverTrigger as-child>
          <Button
            type="button"
            variant="outline"
            :id="triggerId"
            role="combobox"
            :aria-expanded="open"
            :aria-label="label || $t('common.targetPicker.label')"
            :aria-invalid="message !== ''"
            :aria-busy="naming === 'loading'"
            :disabled="disabled || create.isPending.value"
            class="group min-w-0 flex-1 justify-between font-normal"
          >
            <span class="flex min-w-0 items-center gap-2">
              <component :is="shownIcon" v-if="shownIcon" class="size-5" aria-hidden="true" />
              <span
                v-if="shown !== ''"
                class="truncate"
                :class="naming !== 'ready' && 'text-muted-foreground'"
              >{{ shown }}</span>
              <span v-else class="truncate text-muted-foreground">
                {{ $t('common.targetPicker.placeholder') }}
              </span>
            </span>
            <ChevronDown
              class="text-muted-foreground transition-transform group-data-[state=open]:rotate-180 motion-reduce:transition-none"
              aria-hidden="true"
            />
          </Button>
        </PopoverTrigger>
        <PopoverContent
          align="start"
          class="w-(--reka-popover-trigger-width) max-w-[calc(100vw-2rem)] min-w-64 p-0"
        >
          <Command>
            <CommandInput :placeholder="$t('common.targetPicker.search')" />
            <CommandList>
              <CommandEmpty>{{ $t('common.targetPicker.noMatch') }}</CommandEmpty>
              <CommandGroup v-if="showPipelines || clearable">
                <CommandItem
                  v-if="showPipelines"
                  data-pipeline-create
                  :value="CREATE"
                  class="min-h-9"
                  @select="selected = CREATE"
                >
                  <Plus class="size-5" aria-hidden="true" />
                  {{ $t('common.targetPicker.create') }}
                </CommandItem>
                <CommandItem
                  v-if="clearable"
                  :value="NOTHING"
                  class="min-h-9"
                  @select="selected = NOTHING"
                >
                  <Cross class="size-5" aria-hidden="true" />
                  {{ $t('common.targetPicker.nothing') }}
                </CommandItem>
              </CommandGroup>
              <CommandSeparator v-if="showPipelines || clearable" />
              <CommandGroup v-if="showCommands" :heading="$t('common.targetPicker.commands')">
                <CommandItem
                  v-for="row in commandRows"
                  :key="row.id"
                  :value="`command:${row.id} !${row.name}`"
                  class="min-h-9"
                  @select="selected = `command:${row.id}`"
                >
                  <Terminal class="size-5" aria-hidden="true" />
                  {{ `!${row.name}` }}
                </CommandItem>
              </CommandGroup>
              <CommandGroup v-if="showPipelines" :heading="$t('common.targetPicker.pipelines')">
                <CommandItem
                  v-for="row in pipelineRows"
                  :key="row.id"
                  :value="`pipeline:${row.id} ${row.name}`"
                  class="min-h-9"
                  @select="selected = `pipeline:${row.id}`"
                >
                  <Route class="size-5" aria-hidden="true" />
                  {{ row.name }}
                </CommandItem>
              </CommandGroup>
              <template v-if="showActions">
                <CommandGroup
                  v-for="group in groups"
                  :key="group.key"
                  :heading="group.heading"
                >
                  <CommandItem
                    v-for="row in group.rows"
                    :key="row.type"
                    :value="`action:${row.type} ${row.title} ${group.heading}`"
                    class="min-h-9"
                    @select="selected = `action:${row.type}`"
                  >
                    <component :is="group.icon" class="size-5" aria-hidden="true" />
                    {{ row.title }}
                  </CommandItem>
                </CommandGroup>
              </template>
            </CommandList>
          </Command>
        </PopoverContent>
      </Popover>
      <Button
        v-if="target?.kind === 'pipeline' && target.id !== ''"
        as-child
        type="button"
        variant="outline"
        class="flex-none"
      >
        <a :href="editorPath" @click.prevent="openEditor">
          {{ $t('common.targetPicker.open') }}
        </a>
      </Button>
    </div>
    <ActionParamsForm
      v-if="target?.kind === 'action' && target.actionType"
      v-model:params="params"
      :action-type="target.actionType"
      :descriptor="descriptor"
      class="mt-2"
    />
    <!-- A picked pipeline shows its steps in place; its own Save and Discard make a change to it a visible act. -->
    <PipelineStepsInline
      v-if="target?.kind === 'pipeline' && target.id !== '' && known"
      :key="target.id"
      :pipeline-id="target.id"
    />
    <FieldError v-if="message !== ''">{{ message }}</FieldError>
  </Field>
</template>
