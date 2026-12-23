<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A text field for a template (spec row Textarea + Command): typing "{" suggests the helpers of its place.
// Arrow keys move, Enter or Tab inserts "{name}", Esc closes; focus never leaves the textarea.
// The last caret is remembered so a HelperPanel can insert there after focus moved away (insert()).
// A "{name}" no helper accepts gets a quiet note under the field; the text is never blocked.
import {
  computed,
  nextTick,
  ref,
  useId,
  useTemplateRef,
  type ComponentPublicInstance,
} from 'vue';
import { useI18n } from 'vue-i18n';
import AlertTriangle from '~icons/nnz/alert-triangle';

import { useTemplateHelpers, type TemplateContext, type TemplateHelper } from '@/api/templates';
import { usePickLists } from '@/api/pickLists';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { merge } from '@/lib/array';
import { Command, CommandGroup, CommandItem, CommandList } from '@/components/ui/command';
import { Button } from '@/components/ui/button';
import { Field, FieldCount, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Popover, PopoverAnchor, PopoverContent } from '@/components/ui/popover';
import { Textarea } from '@/components/ui/textarea';

import HelperPanel from './HelperPanel.vue';
import { useHelperText } from './useHelperText';
import {
  braced,
  filterHelpers,
  openPlaceholder,
  unknownPlaceholders,
  type OpenPlaceholder,
} from './templatePlaceholders';

const props = withDefaults(
  defineProps<{
    label: string;
    context: TemplateContext;
    eventType?: string;
    placeholder?: string;
    id?: string;
    rows?: number;
    help?: string;
    maxlength?: number;
    dataField?: string;
    disabled?: boolean;
    panel?: boolean;
    // The label stays for screen readers only, for a field inside a list that has its own heading.
    labelHidden?: boolean;
    // Names only the place knows (the variables of earlier steps): suggested after a brace, never flagged unknown.
    localNames?: readonly string[];
  }>(),
  {
    eventType: undefined,
    placeholder: undefined,
    id: undefined,
    rows: undefined,
    help: undefined,
    maxlength: undefined,
    dataField: undefined,
    disabled: false,
    panel: true,
    labelHidden: false,
    localNames: () => [],
  },
);

const text = defineModel<string>({ default: '' });
const { t } = useI18n();
const { describe } = useHelperText();
const generatedId = useId();
const { channelId } = useCurrentChannel();
const id = computed<string>(() => props.id ?? generatedId);
const panelOpen = ref(false);
const panelTarget = { insert: (insertion: string): Promise<void> => insert(insertion) };

const area = useTemplateRef<ComponentPublicInstance>('area');
const helpers = useTemplateHelpers(
  () => props.context,
  () => props.eventType,
);
const known = computed<TemplateHelper[]>(() => helpers.data.value ?? []);

const caret = ref<{ start: number; end: number }>({
  start: text.value.length,
  end: text.value.length,
});
const open = ref<OpenPlaceholder | null>(null);
const active = ref(0);

// The names in scope (the variables of earlier steps) join the bot's helpers in the suggestions, unless a
// helper already has that name.
const variableHelpers = computed<TemplateHelper[]>(() =>
  props.localNames
    .filter((name) =>
      !known.value.some((helper) =>
        helper.key === name))
    .map((name) =>
      ({
        key: name,
        descriptionKey: '',
        sample: '',
      })));
// The channel's pick lists by name, so {list.pick.<name>} completes like the code editor does.
const pickHelper = computed<TemplateHelper | undefined>(() =>
  known.value.find((helper) => helper.key === 'list.pick.<name>'));
const pickLists = usePickLists(channelId, '', 100, { key: 'name', direction: 'asc' });
const listHelpers = computed<TemplateHelper[]>(() => {
  const template = pickHelper.value;

  if (template === undefined)
    return [];

  return (pickLists.data.value?.lists ?? []).map((list) =>
    ({ ...template, key: `list.pick.${list.name}` }));
});
const suggestions = computed(() =>
  merge(known.value, listHelpers.value, variableHelpers.value));
const matches = computed(() =>
  open.value
    ? filterHelpers(suggestions.value, open.value.query)
    : [] as const satisfies readonly TemplateHelper[],
);

function describeRow(helper: TemplateHelper): string {
  return variableHelpers.value.includes(helper)
    ? t('template.field.variable')
    : describe(helper);
}

const showing = computed<boolean>(() => matches.value.length > 0);
// A field can add names only it knows, such as the variables of one built-in reply.
const unknown = computed<string[]>(() =>
  known.value.length > 0
    ? unknownPlaceholders(text.value, known.value)
        .filter((name) => !props.localNames.some((local) => braced(local) === name))
    : [],
);

function element(): HTMLTextAreaElement | null {
  return area.value?.$el instanceof HTMLTextAreaElement
    ? area.value.$el
    : null;
}

function remember(): void {
  const el = element();

  if (el) {
    caret.value = { start: el.selectionStart, end: el.selectionEnd };
  }
}

// Suggestions follow typing and clicks, not arrow keys: Esc must stay closed until the person types again.
function suggest(): void {
  const el = element();

  if (!el) return;

  remember();

  open.value =
    el.selectionStart === el.selectionEnd
      ? openPlaceholder(el.value, el.selectionStart)
      : null;

  active.value = 0;
}

async function replace(from: number, to: number, insertion: string): Promise<void> {
  const el = element();
  const current = text.value;

  text.value = current.slice(0, from) + insertion + current.slice(to);
  const end = from + insertion.length;

  caret.value = { start: end, end };
  open.value = null;
  await nextTick();
  el?.focus();
  el?.setSelectionRange(end, end);
}

// Used by a HelperPanel: puts the text where the caret last was, over any selection.
function insert(insertion: string): Promise<void> {
  return replace(caret.value.start, caret.value.end, insertion);
}

function choose(helper: TemplateHelper | undefined): void {
  if (!helper || !open.value) return;

  void replace(open.value.from, caret.value.start, braced(helper.key));
}

function onKeydown(event: KeyboardEvent): void {
  if (!showing.value) return;

  const last = matches.value.length - 1;

  if (event.key === 'ArrowDown') {
    active.value = active.value >= last
      ? 0
      : active.value + 1;
  } else if (event.key === 'ArrowUp') {
    active.value = active.value <= 0
      ? last
      : active.value - 1;
  } else if (event.key === 'Enter' || event.key === 'Tab') {
    choose(matches.value[active.value]);
  } else if (event.key === 'Escape') {
    open.value = null;
  } else return;

  event.preventDefault();
}

defineExpose({ insert });
</script>

<template>
  <!-- The helper toggle sits in the label row, always visible at the 36px control size. -->
  <Field>
    <div class="flex items-center gap-1.5">
      <FieldLabel :for="id" :class="labelHidden && 'sr-only'">{{ label }}</FieldLabel>
      <FieldInfo v-if="help">{{ help }}</FieldInfo>
      <Button
        v-if="panel && !disabled"
        type="button"
        variant="ghost"
        class="ml-auto font-normal text-muted-foreground"
        data-helper-toggle
        :aria-expanded="panelOpen"
        @mousedown.prevent
        @click="panelOpen = !panelOpen"
      >
        {{ t(panelOpen ? 'template.field.hideHelpers' : 'template.field.showHelpers') }}
      </Button>
      <FieldCount v-if="maxlength" :value="text" :max="maxlength" />
    </div>
    <Popover :open="showing">
      <PopoverAnchor as-child>
        <Textarea
          :id="id"
          ref="area"
          v-model="text"
          :placeholder="placeholder"
          :aria-label="label"
          :rows="rows"
          :class="rows === 1 && 'min-h-9 py-1.5'"
          :maxlength="maxlength"
          :disabled="disabled"
          :data-field="dataField"
          aria-autocomplete="list"
          aria-haspopup="listbox"
          :aria-expanded="showing"
          @input="suggest"
          @click="suggest"
          @keyup="remember"
          @select="remember"
          @keydown="onKeydown"
        />
      </PopoverAnchor>
      <PopoverContent
        align="start"
        class="w-(--reka-popover-trigger-width) gap-0 p-0"
        @open-auto-focus.prevent
        @close-auto-focus.prevent
        @interact-outside.prevent
        @focus-outside.prevent
      >
        <Command :highlight-on-hover="false">
          <CommandList>
            <CommandGroup>
              <CommandItem
                v-for="(helper, index) in matches"
                :key="helper.key"
                :value="helper.key"
                :data-helper="helper.key"
                :class="index === active ? 'bg-muted text-foreground' : ''"
                @mousedown.prevent
                @select="choose(helper)"
              >
                <span class="font-mono font-medium">{{ braced(helper.key) }}</span>
                <span class="min-w-0 flex-1 truncate text-muted-foreground">{{
                  describeRow(helper)
                }}</span>
              </CommandItem>
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
    <div v-if="panel && panelOpen" class="flex flex-col gap-2">
      <div
        data-template-panel
        class="flex h-64 flex-col rounded-2xl border border-border p-2"
      >
        <HelperPanel :target="panelTarget" :context="context" :event-type="eventType" />
      </div>
    </div>
    <p
      v-if="unknown.length > 0"
      data-template-warning
      role="status"
      class="flex items-start gap-1.5 text-xs text-muted-foreground"
    >
      <AlertTriangle class="mt-px size-3.5 shrink-0" />{{
        t('template.field.unknown', { names: unknown.join(' ') })
      }}
    </p>
  </Field>
</template>
