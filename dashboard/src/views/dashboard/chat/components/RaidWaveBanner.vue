<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One raid wave above the chat: who the bot holds back, one press to free them all, and one per person. It is
// tinted, not filled, so it stands out from a chat line and stays quieter than the shield mode bar.
import { computed, ref } from 'vue';
import AlertTriangle from '~icons/nnz/alert-triangle';
import ChevronDown from '~icons/nnz/chevron-down';
import Cross from '~icons/nnz/cross';

import type { RaidWave } from '@/api/raidWaves';
import ActionRow from '@/components/layout/ActionRow.vue';
import DateTime from '@/components/layout/DateTime.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';

const props = defineProps<{
  wave: RaidWave;
  releasingAll: boolean;
  // The person being freed now, or null.
  releasingId: string | null;
}>();

defineEmits<{
  releaseAll: [];
  release: [platformUserId: string];
  hide: [];
}>();

const open = defineModel<boolean>('open', { required: true });

// A wave can hold hundreds of accounts, so the list opens in steps and leaves room for the chat.
const firstAccounts = 5;
const moreAccounts = 20;

const shown = ref(firstAccounts);
const accounts = computed(() => props.wave.accounts.slice(0, shown.value));
const remaining = computed(() => props.wave.accounts.length - accounts.value.length);
const words = computed(() =>
  props.wave.watchOnly
    ? 'dashboard.chat.raidWave.watchOnly'
    : 'dashboard.chat.raidWave.held');
</script>

<template>
  <Collapsible
    v-model:open="open"
    :data-raid-wave="wave.id"
    :data-watch-only="wave.watchOnly || undefined"
    class="border-b border-warning/50 bg-warning/10 text-sm"
  >
    <div class="flex items-start gap-2 py-1 pr-1 pl-3">
      <AlertTriangle class="mt-2 size-5 flex-none text-warning" aria-hidden="true" />
      <div class="flex min-w-0 flex-1 flex-wrap items-center gap-x-3 gap-y-1">
        <div class="min-w-0 flex-[1_1_14rem] py-1">
          <p role="status" class="font-medium text-balance">
            {{ $t(`${words}.title`, { count: wave.accounts.length }) }}
          </p>
          <p class="text-xs text-balance text-muted-foreground">
            <DateTime :value="wave.openedAt" />
            {{ $t(`${words}.detail`) }}
          </p>
        </div>
        <div class="flex flex-wrap items-center gap-1">
          <Button
            v-if="!wave.watchOnly"
            data-raid-wave-release-all
            variant="outline"
            size="sm"
            :loading="releasingAll"
            :disabled="releasingId !== null"
            @click="$emit('releaseAll')"
          >
            {{ $t('dashboard.chat.raidWave.releaseAll') }}
          </Button>
          <CollapsibleTrigger as-child>
            <Button data-raid-wave-toggle variant="ghost" size="sm" class="group">
              {{ $t('dashboard.chat.raidWave.accounts') }}
              <ChevronDown
                class="size-4 transition-transform group-data-[state=open]:rotate-180"
                aria-hidden="true"
              />
            </Button>
          </CollapsibleTrigger>
        </div>
      </div>
      <Button
        data-raid-wave-hide
        variant="ghost"
        size="icon"
        class="flex-none text-muted-foreground"
        :aria-label="$t('dashboard.chat.raidWave.hide')"
        @click="$emit('hide')"
      >
        <Cross class="size-5" aria-hidden="true" />
      </Button>
    </div>
    <CollapsibleContent>
      <!-- The banner is the box already, so the group is only its rows and dividers. -->
      <div data-panel-rows class="border-t border-border">
        <RowGroup role="list">
          <ActionRow
            v-for="account in accounts"
            :key="account.platformUserId"
            role="listitem"
            :data-raid-wave-account="account.platformUserId"
          >
            <template #text>
              <UserName
                :user-id="account.platformUserId"
                :platform="wave.provider"
                :name="account.login"
              />
              <p class="truncate text-xs text-muted-foreground" :title="account.sample">
                {{ account.sample }}
              </p>
            </template>
            <Button
              v-if="!wave.watchOnly"
              data-raid-wave-release
              variant="ghost"
              size="sm"
              :aria-label="$t('dashboard.chat.raidWave.releaseOne', { name: account.login })"
              :loading="releasingId === account.platformUserId"
              :disabled="releasingAll || releasingId !== null"
              @click="$emit('release', account.platformUserId)"
            >
              {{ $t('dashboard.chat.raidWave.release') }}
            </Button>
          </ActionRow>
        </RowGroup>
      </div>
      <ShowMoreFooter v-if="remaining > 0" :remaining="remaining" @more="shown += moreAccounts" />
    </CollapsibleContent>
  </Collapsible>
</template>
