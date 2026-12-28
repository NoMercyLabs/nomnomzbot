<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Recaps tab: every kept stream recap (the end credits), newest first. Opening one shows it drawn by the real
// raid_recap widget; "Save as PNG" saves it at the size of the stream it was made for.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import ArrowDown from '~icons/nnz/arrow-down';
import ArrowsUpDown from '~icons/nnz/arrow-arrows-up-down';
import ArrowUp from '~icons/nnz/arrow-up';

import { RECAP_PAGE_SIZE, useStreamRecaps, withChannel, type StreamRecap, type StreamRecapPage } from '@/api/streamRecaps';
import { useWidgets } from '@/api/widgets';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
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
} from '@/components/ui/dialog';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useTableSort } from '@/composables/useTableSort';
import { useTime } from '@/composables/useTime';
import { DASH } from '@/lib/text';

import { overlayKind } from '../overlays/components/overlayKind';
import RecapDetails from './RecapDetails.vue';
import RecapDownloadAll from './RecapDownloadAll.vue';
import RecapPreview from './RecapPreview.vue';
import { recapFileNames, recapResolution } from './recapExport';

const { t, n } = useI18n();
const time = useTime();
const { channelId, current: channel } = useCurrentChannel();
const page = 'dashboard.analytics.recaps';

// Every column sorts. The width classes are fixed so the table never reflows when a title or a number changes; the
// title takes what is left.
const COLUMNS = [
  {
    key: 'started',
    width: 'w-32',
    hidden: '',
  },
  {
    key: 'title',
    width: '',
    hidden: '',
  },
  {
    key: 'length',
    width: 'w-28',
    hidden: '',
  },
  {
    key: 'peak',
    width: 'w-24',
    hidden: '',
  },
  {
    key: 'chat',
    width: 'w-24',
    hidden: '',
  },
] as const;
const sort = useTableSort(['started', 'title', 'length', 'peak', 'chat'], {
  fallback: { column: 'started', direction: 'desc' },
  ascending: ['title'],
});

const current = ref(1);
const recaps = useStreamRecaps(channelId);
const kept = computed<StreamRecap[]>(() =>
  (recaps.data.value?.recaps ?? []).map((recap) => withChannel(recap, channel.value)));
const sortedRows = computed(() => sort.sorted(kept.value, sortValue));
const rows = computed(() =>
  sortedRows.value.slice((current.value - 1) * RECAP_PAGE_SIZE, current.value * RECAP_PAGE_SIZE));
const state = usePanelState(recaps, (data: StreamRecapPage) =>
  data.recaps.length === 0);
const total = computed(() => recaps.data.value?.total ?? 0);
const pages = computed(() => Math.max(1, Math.ceil(total.value / RECAP_PAGE_SIZE)));

watch([sort.column, sort.direction], () => {
  current.value = 1;
});

function sortValue(recap: StreamRecap, column: (typeof COLUMNS)[number]['key']): number | string {
  const values = {
    started: Date.parse(recap.fromAt ?? ''),
    title: recap.stats.stream.title ?? '',
    length: Number(recap.stats.duration ?? 0),
    peak: Number(recap.stats.peakViewers ?? -1),
    chat: Number(recap.stats.chat?.messages ?? 0),
  } as const satisfies Record<(typeof COLUMNS)[number]['key'], number | string>;

  return values[column];
}

function ariaSort(column: (typeof COLUMNS)[number]['key']): 'ascending' | 'descending' | 'none' {
  if (sort.column.value !== column)
    return 'none';

  return sort.direction.value === 'asc'
    ? 'ascending'
    : 'descending';
}

const opened = ref<StreamRecap | null>(null);
const preview = ref<InstanceType<typeof RecapPreview> | null>(null);
const saving = ref(false);
const failed = ref(false);
const downloadingAll = ref(false);

const resolution = computed(() => recapResolution(opened.value ?? {}));

// The channel's own recap overlay: the widget that listens for the recap event, first one that is switched on.
const widgets = useWidgets(channelId);
const recapWidget = computed(() => {
  const found = (widgets.data.value ?? []).filter((widget) =>
    overlayKind(widget.eventSubscriptions).key === 'raid');

  return found.find((widget) => widget.isEnabled) ?? found[0];
});

function started(recap: StreamRecap): string {
  return time.weekdayDate(recap.fromAt);
}

function length(recap: StreamRecap): string {
  return recap.stats.duration === null || recap.stats.duration === undefined
    ? DASH
    : time.duration(Number(recap.stats.duration));
}

// A stream without viewer samples has no known peak: a dash, never 0.
function peak(recap: StreamRecap): string {
  return recap.stats.peakViewers === null || recap.stats.peakViewers === undefined
    ? DASH
    : n(Number(recap.stats.peakViewers));
}

function title(recap: StreamRecap): string {
  return recap.stats.stream.title || DASH;
}

function chat(recap: StreamRecap): string {
  const messages = recap.stats.chat?.messages;

  return messages === null || messages === undefined
    ? DASH
    : n(Number(messages));
}

function close(open: boolean): void {
  if (!open) {
    opened.value = null;
  }
}

async function save(): Promise<void> {
  if (!preview.value || !opened.value) return;

  const [name] = recapFileNames([opened.value]);

  saving.value = true;
  failed.value = false;

  try {
    const link = document.createElement('a');

    link.href = await preview.value.capture();
    link.download = name!;
    link.click();
  } catch {
    failed.value = true;
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col p-4 lg:p-6">
    <PanelCard
      data-analytics-recaps
      :title="t(`${page}.title`)"
      :description="t(`${page}.count`, { count: recaps.data.value?.total ?? 0 })"
      :state="state"
      :empty-text="t(`${page}.empty`)"
      :error-text="t('dashboard.analytics.error')"
      :error="recaps.error.value"
      @retry="recaps.refetch()"
    >
      <template #actions>
        <Button
          v-if="recapWidget && kept.length"
          variant="outline"
          size="sm"
          data-recap-download-all
          @click="downloadingAll = true"
        >
          {{ t(`${page}.all.button`) }}
        </Button>
      </template>
      <!-- Below md each recap is a labeled card, so no column runs past the panel edge; the header stays as
           a row of sort buttons. -->
      <Table stacked class="table-fixed md:min-w-176">
        <TableHeader class="max-md:block">
          <TableRow class="hover:bg-transparent max-md:flex-row max-md:flex-wrap max-md:gap-1 max-md:border-0 max-md:p-0">
            <TableHead class="w-16 max-md:hidden" />
            <TableHead
              v-for="column in COLUMNS"
              :key="column.key"
              class="max-md:w-auto max-md:px-0"
              :class="[column.width, column.hidden]"
              :aria-sort="ariaSort(column.key)"
            >
              <Button
                variant="ghost"
                size="sm"
                class="gap-1.5! md:-ml-2.5"
                :data-sort="column.key"
                @click="sort.press(column.key)"
              >
                {{ t(`${page}.columns.${column.key}`) }}
                <ArrowUp v-if="sort.column.value === column.key && sort.direction.value === 'asc'" class="size-4" />
                <ArrowDown v-else-if="sort.column.value === column.key" class="size-4" />
                <ArrowsUpDown v-else class="size-4 text-muted-foreground" />
              </Button>
            </TableHead>
            <TableHead class="w-24 max-md:hidden" />
          </TableRow>
        </TableHeader>
        <TableBody>
          <TableRow v-for="recap in rows" :key="recap.streamId" data-recap-row>
            <TableCell stack="title">
              <Avatar class="size-10 rounded-md">
                <AvatarImage :src="recap.stats.channel?.avatarUrl ?? ''" alt="" />
                <AvatarFallback class="rounded-md">{{ recap.stats.channel?.name?.slice(0, 1) }}</AvatarFallback>
              </Avatar>
            </TableCell>
            <TableCell class="truncate font-medium" :label="t(`${page}.columns.started`)">{{ started(recap) }}</TableCell>
            <TableCell stack="title" class="truncate" :title="recap.stats.stream.title ?? ''">{{ title(recap) }}</TableCell>
            <TableCell class="tabular-nums" :label="t(`${page}.columns.length`)">{{ length(recap) }}</TableCell>
            <TableCell class="tabular-nums" :label="t(`${page}.columns.peak`)">{{ peak(recap) }}</TableCell>
            <TableCell class="tabular-nums" :label="t(`${page}.columns.chat`)">{{ chat(recap) }}</TableCell>
            <TableCell stack="actions" class="text-right">
              <Button variant="outline" size="sm" data-recap-open @click="opened = recap">{{ t(`${page}.open`) }}</Button>
            </TableCell>
          </TableRow>
        </TableBody>
      </Table>
      <div v-if="pages > 1" class="flex items-center justify-end gap-2 px-2 pt-3">
        <Button variant="ghost" size="sm" :disabled="current <= 1" @click="current--">{{ t(`${page}.previous`) }}</Button>
        <span class="text-sm text-muted-foreground tabular-nums">{{ t(`${page}.page`, { current, pages }) }}</span>
        <Button variant="ghost" size="sm" :disabled="current >= pages" @click="current++">{{ t(`${page}.next`) }}</Button>
      </div>
    </PanelCard>

    <Dialog :open="opened !== null" @update:open="close">
      <DialogContent class="sm:max-w-4xl" :show-close-button="false">
        <DialogHeader>
          <DialogTitle>{{ opened ? title(opened) : '' }}</DialogTitle>
          <DialogDescription>
            {{ t(`${page}.${resolution.assumed ? 'sizeAssumed' : 'size'}`, { width: resolution.width, height: resolution.height }) }}
          </DialogDescription>
        </DialogHeader>
        <DialogBody>
          <RecapPreview v-if="opened && recapWidget && channelId"
                        ref="preview"
                        :key="recapWidget.id"
                        :channel-id="channelId"
                        :widget="recapWidget"
                        :recap="opened"
                        :size="resolution"
          />
          <template v-else-if="opened">
            <p class="text-sm text-muted-foreground">{{ t(`${page}.details.noOverlay`) }}</p>
            <RecapDetails :recap="opened" />
          </template>
        </DialogBody>
        <!-- Below the scroll part, so a failed save is always in view. -->
        <InlineNotice v-if="failed" tone="error" compact>{{ t(`${page}.failed`) }}</InlineNotice>
        <DialogFooter>
          <DialogClose as-child>
            <Button variant="outline">{{ t(`${page}.close`) }}</Button>
          </DialogClose>
          <Button v-if="recapWidget"
                  :loading="saving"
                  :disabled-reason="preview?.ready ? undefined : $t('common.off.waitForData')"
                  data-recap-save
                  @click="save"
          >
            {{ t(`${page}.save`) }}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>

    <Dialog v-model:open="downloadingAll">
      <!-- A stray click beside the dialog must not throw away the pictures that are already made. -->
      <DialogContent class="sm:max-w-2xl" :show-close-button="false" @interact-outside.prevent>
        <RecapDownloadAll
          v-if="recapWidget && channelId"
          :channel-id="channelId"
          :widget="recapWidget"
          :recaps="kept"
          @done="downloadingAll = false"
        />
      </DialogContent>
    </Dialog>
  </div>
</template>
