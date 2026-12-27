<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';
import Inbox from '~icons/nnz/inbox';

import { useActionRequired, useDismissActionRequired } from '@/api/actionRequired';
import TypedLines from '@/components/layout/TypedLines.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';
import { useAttentionWords } from '@/composables/useAttentionWords';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';
import { type SaveError, useSaveErrorsStore } from '@/stores/saveErrors';

import { pageLabel } from './pageLabels';

const { t } = useI18n();
const wordsOf = useAttentionWords();
const { channelId } = useCurrentChannel();
const { data: items } = useActionRequired(channelId);
const { mutate: dismissItem } = useDismissActionRequired(channelId);
const saveErrors = useSaveErrorsStore();
const open = ref(false);
const count = computed(() => (items.value?.length ?? 0) + saveErrors.items.length);
// Goes up when something new comes in, never when an item is dismissed: each step pulses the button three times.
const arrivals = ref(0);
const router = useRouter();

watch(count, (now, before = 0) => {
  if (now > before) {
    arrivals.value += 1;
  }
}, { immediate: true });

// The page a failed save came from, by its sidebar name; a page outside the sidebar keeps its address.
function pageOf(failed: SaveError): string {
  const label = pageLabel(router?.resolve(failed.where).name);

  return label
    ? t(`frame.nav.${label}`)
    : failed.where;
}

function titleOf(failed: SaveError): string {
  return failed.what
    ? t('frame.inbox.notSaved', { what: t(`frame.inbox.what.${failed.what.key}`, failed.what.params ?? {}) })
    : t(failed.titleKey);
}

const attention = computed(() =>
  (items.value ?? []).map((item) => ({ id: item.id, ...wordsOf(item) })),
);
</script>

<template>
  <ResponsivePopover v-model:open="open">
    <ResponsivePopoverTrigger>
      <!-- Empty it is a quiet icon. With something in it, it is the loudest control of the header. -->
      <Button
        :variant="count ? 'attention' : 'outline'"
        :size="count ? 'default' : 'icon'"
        :class="count ? '[--button-icon:20px]!' : 'button-icon-only'"
        data-error-inbox
      >
        <Inbox class="size-5" aria-hidden="true" />
        <!-- On a phone-wide pane the icon and the count show; the words stay as its accessible name. -->
        <span :class="count ? '@max-md:sr-only' : 'sr-only'">{{ t('frame.inbox.title') }}</span>
        <!-- Between the words and the count: frame.css pads a button by its first and last child. -->
        <span
          v-if="count && arrivals"
          :key="`pulse-${arrivals}`"
          data-inbox-pulse
          aria-hidden="true"
          class="inbox-pulse pointer-events-none absolute inset-0 rounded-full"
        />
        <!-- As wide as the icon at the other end, so both ends keep the same space. -->
        <span
          v-if="count"
          data-inbox-count
          data-icon="inline-end"
          class="min-w-5 translate-y-px text-center tabular-nums"
        >{{ count }}</span>
      </Button>
    </ResponsivePopoverTrigger>
    <ResponsivePopoverContent align="end" class="w-80 gap-0 p-0" :title="t('frame.inbox.title')">
      <h2 class="border-b border-border px-4 py-3 text-sm font-semibold">
        {{ t('frame.inbox.title') }}
      </h2>
      <p v-if="!count" class="px-4 py-6 text-sm text-muted-foreground">
        {{ t('frame.inbox.empty') }}
      </p>
      <ul v-else class="flex flex-col p-1 md:max-h-80 md:overflow-y-auto">
        <li
          v-for="failed in saveErrors.items"
          :key="failed.id"
          class="flex flex-col gap-1 rounded-md px-3 py-2"
        >
          <span class="flex items-center gap-2">
            <span class="text-sm font-medium" data-save-what>{{ titleOf(failed) }}</span>
            <Badge v-if="failed.count > 1" variant="secondary" data-save-count>{{ failed.count }}</Badge>
          </span>
          <span class="text-sm text-muted-foreground" data-save-where>{{
            t('frame.inbox.on', { page: pageOf(failed) })
          }}</span>
          <span class="text-sm text-muted-foreground" data-save-why>{{
            failed.refusal ? errorText(failed.refusal, t) : t(failed.messageKey)
          }}</span>
          <div class="mt-1 flex items-center gap-1 self-start">
            <Button variant="outline" size="sm" as-child class="text-foreground">
              <RouterLink :to="failed.where" @click="open = false">
                <span>{{ t('frame.inbox.open') }}</span>
              </RouterLink>
            </Button>
            <Button variant="ghost" size="sm" class="text-muted-foreground" @click="saveErrors.dismiss(failed.id)">
              {{ t('frame.inbox.dismiss') }}
            </Button>
          </div>
        </li>
        <li
          v-for="item in attention"
          :key="item.id"
          class="flex flex-col gap-1 rounded-md px-3 py-2"
        >
          <span class="text-sm font-medium text-balance">{{ item.title }}</span>
          <span v-if="item.message" class="text-sm wrap-break-word whitespace-pre-line text-balance text-muted-foreground"><TypedLines :text="item.message" /></span>
          <div class="mt-1 flex items-center gap-1 self-start">
            <Button v-if="item.route"
                    variant="outline"
                    size="sm"
                    as-child
                    class="text-foreground"
            >
              <RouterLink :to="item.route" @click="open = false">
                <span>{{ item.open ?? t('frame.inbox.open') }}</span>
              </RouterLink>
            </Button>
            <Button variant="ghost" size="sm" class="text-muted-foreground" @click="dismissItem(item.id)">
              {{ t('frame.inbox.dismiss') }}
            </Button>
          </div>
        </li>
      </ul>
    </ResponsivePopoverContent>
  </ResponsivePopover>
</template>

<style scoped>
@keyframes inbox-pulse {
  from {
    box-shadow: 0 0 0 0 var(--warning);
  }

  to {
    box-shadow: 0 0 0 12px transparent;
  }
}

@media (prefers-reduced-motion: no-preference) {
  .inbox-pulse {
    animation: inbox-pulse 1.2s ease-out 3;
  }
}
</style>
