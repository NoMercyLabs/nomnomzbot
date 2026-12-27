<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How a person gets to moderate: the streamer adds them. The page asks the bot again while this shows, so the
// channel appears here as soon as the streamer did that.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { forgetChannelLists, type ArrivalChannel } from '@/api/arrival';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { Button } from '@/components/ui/button';

import PublicWait from '../../components/PublicWait.vue';
import TaskActions from '../../components/TaskActions.vue';

const props = defineProps<{
  login: string;
  platform: string;
  channels: readonly ArrivalChannel[];
}>();
const emit = defineEmits<{ back: [] }>();

const { t } = useI18n();
const sentence = computed<string>(() =>
  t('site.welcome.helper.sentence', { platform: props.platform, login: props.login }));

function address(channel: ArrivalChannel): string {
  return `/app/u/${encodeURIComponent(channel.login)}`;
}
</script>

<template>
  <div class="flex flex-col gap-4">
    <TaskActions v-if="channels.length > 0" data-slot="helped-channels">
      <p class="text-sm">{{ $t('site.welcome.helper.found') }}</p>
      <Button
        v-for="(channel, index) in channels"
        :key="channel.id"
        as-child
        :variant="index === 0 ? 'default' : 'outline'"
      >
        <RouterLink :to="address(channel)" @click="forgetChannelLists">{{
          $t('site.welcome.helper.open', { channel: channel.name })
        }}</RouterLink>
      </Button>
    </TaskActions>
    <template v-else>
      <p class="text-sm text-balance">{{ $t('site.welcome.helper.explain') }}</p>
      <blockquote
        data-slot="ask-streamer"
        class="rounded-md border border-border bg-muted p-3 text-sm wrap-break-word select-all"
      >
        {{ sentence }}
      </blockquote>
      <CopyLinkButton code main :url="sentence" :label="$t('site.welcome.helper.copy')" />
      <PublicWait>{{ $t('site.welcome.helper.waiting') }}</PublicWait>
    </template>
    <Button variant="ghost" class="w-full" @click="emit('back')">{{ $t('site.welcome.back') }}</Button>
  </div>
</template>
