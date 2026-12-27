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
// The editor's settings: one icon in the code panel's bottom bar opens this dialog. Every control changes the
// live editor at once, and the viewer's choices are kept (useEditorSettings). The editor's own instance of the
// settings and this one share the storage, so a change here reaches the editor without a prop.
import type { AcceptableValue } from 'reka-ui';
import { ref } from 'vue';
import SettingsIcon from '~icons/nnz/settings';
import IconAction from '@/components/layout/IconAction.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogBody,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';
import { Field, FieldLabel } from '@/components/ui/field';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { EDITOR_PALETTE_NAMES } from './monaco/editor-palettes';
import { FONT_SIZES, TAB_SIZES, useEditorSettings } from './useEditorViewOptions';

const settings = useEditorSettings();
const open = ref(false);

interface Choice {
  id: string;
  model: { value: string | number };
  options: readonly (string | number)[];
}

interface Toggle {
  id: string;
  model: { value: boolean };
}

const groups = [
  {
    id: 'appearance',
    choices: [
      {
        id: 'theme',
        model: settings.theme,
        options: ['match', 'light', 'dark', ...EDITOR_PALETTE_NAMES],
      },
      {
        id: 'fontSize',
        model: settings.fontSize,
        options: FONT_SIZES,
      },
    ],
    toggles: [],
  },
  {
    id: 'indentation',
    choices: [
      {
        id: 'tabSize',
        model: settings.tabSize,
        options: TAB_SIZES,
      },
      {
        id: 'indent',
        model: settings.indent,
        options: ['spaces', 'tabs'],
      },
    ],
    toggles: [],
  },
  {
    id: 'display',
    choices: [
      {
        id: 'whitespace',
        model: settings.whitespace,
        options: ['none', 'boundary', 'all'],
      },
    ],
    toggles: [
      { id: 'wrap', model: settings.wrap },
      { id: 'minimap', model: settings.minimap },
      { id: 'lineNumbers', model: settings.lineNumbers },
      { id: 'stickyScroll', model: settings.stickyScroll },
      { id: 'bracketColors', model: settings.bracketColors },
      { id: 'ligatures', model: settings.ligatures },
    ],
  },
  {
    id: 'checks',
    choices: [],
    toggles: [{ id: 'strictRules', model: settings.strictRules }],
  },
  {
    id: 'keyboard',
    choices: [],
    toggles: [{ id: 'vim', model: settings.vim }],
  },
] as const satisfies readonly {
  id: string;
  choices: readonly Choice[];
  toggles: readonly Toggle[];
}[];

// The select hands back text; a number setting takes the number.
function choose(model: Choice['model'], value: AcceptableValue): void {
  model.value = typeof model.value === 'number'
    ? Number(value)
    : String(value);
}
</script>

<template>
  <Dialog v-model:open="open">
    <DialogTrigger as-child>
      <IconAction :label="$t('codeEditor.labels.editorSettings')" data-editor-settings-open>
        <SettingsIcon class="size-5" aria-hidden="true" />
      </IconAction>
    </DialogTrigger>
    <DialogContent
      class="gap-4 p-4"
      :show-close-button="false"
      data-editor-settings
    >
      <DialogHeader>
        <DialogTitle>{{ $t('codeEditor.labels.editorSettings') }}</DialogTitle>
        <DialogDescription class="sr-only">
          {{ $t('codeEditor.settings.description') }}
        </DialogDescription>
      </DialogHeader>
      <DialogBody class="-mx-4 gap-4 px-4">
        <section v-for="group in groups" :key="group.id" class="flex flex-col gap-2">
          <h3 class="text-xs font-medium text-muted-foreground">
            {{ $t(`codeEditor.settings.groups.${group.id}`) }}
          </h3>
          <Field v-for="choice in group.choices" :key="choice.id" orientation="horizontal">
            <FieldLabel :for="`editor-setting-${choice.id}`">
              {{ $t(`codeEditor.settings.${choice.id}`) }}
            </FieldLabel>
            <Select
              :model-value="String(choice.model.value)"
              @update:model-value="choose(choice.model, $event)"
            >
              <SelectTrigger
                :id="`editor-setting-${choice.id}`"
                size="sm"
                class="w-52"
                :data-setting="choice.id"
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent position="popper">
                <SelectItem v-for="option in choice.options" :key="option" :value="String(option)">
                  {{ typeof option === 'number' ? option : $t(`codeEditor.settings.values.${option}`) }}
                </SelectItem>
              </SelectContent>
            </Select>
          </Field>
          <Field v-for="toggle in group.toggles" :key="toggle.id" orientation="horizontal">
            <FieldLabel :for="`editor-setting-${toggle.id}`">
              {{ $t(`codeEditor.settings.${toggle.id}`) }}
            </FieldLabel>
            <Switch :id="`editor-setting-${toggle.id}`" v-model="toggle.model.value" :data-setting="toggle.id" />
          </Field>
        </section>
      </DialogBody>
      <DialogFooter class="sm:justify-between">
        <Button variant="ghost" data-setting-reset @click="settings.reset()">
          {{ $t('codeEditor.settings.reset') }}
        </Button>
        <DialogClose as-child>
          <Button>
            {{ $t('codeEditor.settings.done') }}
          </Button>
        </DialogClose>
      </DialogFooter>
    </DialogContent>
  </Dialog>
</template>
