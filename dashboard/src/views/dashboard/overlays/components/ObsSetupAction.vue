<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one button on an overlay row that sets it up in OBS, and the dialog it opens. Not loaded in OBS yet: the
// button says Connect. Loaded: it says Configure. Both open the same dialog, which teaches the frame size and the
// two OBS boxes from the catalog, and holds the Copy address button. The address holds a secret token, so the page
// never prints it: Copy asks for it only when pressed. One primary per group: the button is primary only when the
// parent says it is the next thing to do; the Copy button in the dialog is primary until the overlay is loaded.
import Check from '~icons/nnz/check';
import Copy from '~icons/nnz/file-copy';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ObsBrowserSource } from '@/api/widgets';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogBody,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import CopyStatus from '@/components/layout/CopyStatus.vue';
import { useCopy } from '@/composables/useCopy';
import { useObsRepairsWidgets } from '@/composables/useObsRepairsWidgets';

import ObsAddToScene from './ObsAddToScene.vue';

const FULL_WIDTH = 1920;
const FULL_HEIGHT = 1080;

const props = withDefaults(
  defineProps<{
    title: string;
    setup?: ObsBrowserSource | null;
    connected: boolean;
    primary?: boolean;
    // Why the button is off; left out, it is on.
    disabledReason?: string;
    expected?: boolean;
    // A row that already shows a health dot beside this action: the stranded sentence would only
    // repeat what the dot already says, so it is dropped here and left full-length everywhere else.
    compact?: boolean;
    // The key the bot installs this overlay by (a widget id or a system overlay key): with it, the dialog can put
    // the overlay into an OBS scene itself, at its own size and under its own name.
    placeKey?: string | null;
    resolveAddress: () => Promise<string | null | undefined>;
  }>(),
  {
    setup: null,
    placeKey: null,
    primary: false,
    disabledReason: undefined,
    expected: false,
    compact: false,
  },
);

const { t } = useI18n();

// An overlay that is switched on and expected in OBS, but has no live connection to the bot, shows nothing on stream.
// When the bot controls OBS it reloads that source by itself, so the warning is only for the setups where it cannot.
const repairs = useObsRepairsWidgets();
const stranded = computed<boolean>(() => props.expected && !props.connected && !repairs.value);

const open = ref<boolean>(false);
const placing = ref<boolean>(false);
const { copy, copied, failed: copyFailed, message: copyMessage } = useCopy();

const sizeKey = computed<string>(() => {
  const { width, height } = props.setup ?? { width: 0, height: 0 };

  if (width === FULL_WIDTH && height === FULL_HEIGHT)
    return 'dashboard.overlays.setup.size.full';

  return width === 1 && height === 1
    ? 'dashboard.overlays.setup.size.tiny'
    : 'dashboard.overlays.setup.size.other';
});

const facts = computed<{
  id: string;
  label: string;
  value: string;
}[]>(() => {
  if (!props.setup)
    return [];

  const { width, height, controlAudioViaObs, shutdownWhenHidden } = props.setup;

  return [
    {
      id: 'size',
      label: t('dashboard.overlays.setup.size.label'),
      value: t(sizeKey.value, { width, height }),
    },
    // A size read from an overlay's own code says nothing about sound, so only a declared sound gets a line.
    ...(controlAudioViaObs
      ? [{
          id: 'audio',
          label: t('dashboard.overlays.setup.audio.label'),
          value: t('dashboard.overlays.setup.audio.on'),
        }]
      : []),
    {
      id: 'shutdown',
      label: t('dashboard.overlays.setup.shutdown.label'),
      value: t(
        shutdownWhenHidden
          ? 'dashboard.overlays.setup.shutdown.on'
          : 'dashboard.overlays.setup.shutdown.off',
      ),
    },
  ];
});

async function copyAddress(): Promise<void> {
  const address = await props.resolveAddress();

  if (!address) return;

  await copy(address);
}
</script>

<template>
  <span
    v-if="stranded && !compact"
    role="alert"
    data-obs-setup-warning
    class="font-medium text-destructive"
    :title="$t('dashboard.overlays.setup.strandedHint')"
  >
    <StatusBadge tone="bad" :label="$t('dashboard.overlays.setup.stranded')" />
  </span>
  <Button
    :variant="primary && !connected ? 'default' : 'outline'"
    :disabled-reason="disabledReason"
    data-obs-setup-open
    @click="open = true"
  >
    {{ $t(connected ? 'dashboard.overlays.setup.configure' : 'dashboard.overlays.setup.connect') }}
  </Button>
  <Dialog v-model:open="open">
    <DialogContent data-obs-setup-dialog :show-close-button="false">
      <DialogHeader>
        <DialogTitle>{{ $t('dashboard.overlays.setup.title', { name: title }) }}</DialogTitle>
        <DialogDescription>{{ $t('dashboard.overlays.setup.description') }}</DialogDescription>
      </DialogHeader>
      <DialogBody>
        <p class="flex items-center gap-2 text-sm text-muted-foreground" data-obs-setup-status>
          <span class="dot" :class="connected ? 'ok' : 'warn'" aria-hidden="true" />
          {{ $t(connected ? 'dashboard.overlays.setup.loaded' : 'dashboard.overlays.setup.notLoaded') }}
        </p>
        <dl v-if="facts.length" class="grid gap-3" data-obs-setup-facts>
          <div v-for="fact in facts" :key="fact.id" :data-obs-setup-fact="fact.id">
            <dt class="text-sm font-medium">{{ fact.label }}</dt>
            <dd class="text-sm text-muted-foreground">{{ fact.value }}</dd>
          </div>
        </dl>
        <div>
          <p class="mb-1 text-sm font-medium">{{ $t('dashboard.overlays.setup.stepsTitle') }}</p>
          <ol class="list-decimal pl-5 text-sm text-muted-foreground">
            <li>{{ $t('dashboard.overlays.setup.steps.copy') }}</li>
            <li>{{ $t('dashboard.overlays.setup.steps.add') }}</li>
            <li>{{ $t('dashboard.overlays.setup.steps.set') }}</li>
          </ol>
        </div>
        <ObsAddToScene
          v-if="placeKey"
          v-model:shown="placing"
          :place-key="placeKey"
          :name="title"
          @placed="open = false"
        />
      </DialogBody>
      <!-- Below the scroll part, so the answer to Copy is always in view. -->
      <CopyStatus :message="copyMessage" :failed="copyFailed" />
      <div class="flex flex-none justify-end gap-2">
        <DialogClose as-child>
          <Button variant="ghost" data-obs-setup-close>{{ $t('common.close') }}</Button>
        </DialogClose>
        <Button
          :variant="connected || placing ? 'outline' : 'default'"
          data-obs-setup-copy
          @click="copyAddress"
        >
          <component :is="copied ? Check : Copy" aria-hidden="true" />
          {{ $t(copied ? 'dashboard.overlays.setup.copied' : 'dashboard.overlays.setup.copy') }}
        </Button>
      </div>
    </DialogContent>
  </Dialog>
</template>
