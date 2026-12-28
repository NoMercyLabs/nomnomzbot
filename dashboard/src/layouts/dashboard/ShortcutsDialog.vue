<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The list of keyboard shortcuts the page on screen offers, opened with "?" as on GitHub and Discord.
import { computed, onScopeDispose } from 'vue';

import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogBody,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogTitle,
} from '@/components/ui/dialog';
import { Kbd, KbdGroup } from '@/components/ui/kbd';
import {
  keyCaps,
  shortcutListOpen,
  useShortcut,
  useShortcutList,
  type Shortcut,
} from '@/composables/useShortcut';

const list = useShortcutList();

// Two search fields on one page both answer "/", but the list names it once.
const shown = computed<Shortcut[]>(() =>
  [...new Map(list.value.map((shortcut) =>
    [`${shortcut.mod}${shortcut.key}${shortcut.label}`, shortcut])).values()]);

useShortcut({ key: '?', label: 'common.shortcuts.list' }, () => {
  shortcutListOpen.value = !shortcutListOpen.value;
});

// A frame that leaves takes its open list with it.
onScopeDispose(() => {
  shortcutListOpen.value = false;
});
</script>

<template>
  <Dialog v-model:open="shortcutListOpen">
    <DialogContent data-shortcuts :show-close-button="false" class="sm:max-w-md">
      <DialogTitle>{{ $t('common.shortcuts.title') }}</DialogTitle>
      <DialogDescription>{{ $t('common.shortcuts.description') }}</DialogDescription>
      <DialogBody>
        <dl class="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 text-sm">
          <template v-for="shortcut in shown" :key="`${shortcut.mod}${shortcut.key}${shortcut.label}`">
            <dt data-shortcut-label>{{ $t(shortcut.label) }}</dt>
            <dd>
              <KbdGroup>
                <Kbd v-for="cap in keyCaps(shortcut)" :key="cap">{{ cap }}</Kbd>
              </KbdGroup>
            </dd>
          </template>
        </dl>
      </DialogBody>
      <DialogFooter>
        <DialogClose as-child>
          <Button variant="outline">{{ $t('common.close') }}</Button>
        </DialogClose>
      </DialogFooter>
    </DialogContent>
  </Dialog>
</template>
