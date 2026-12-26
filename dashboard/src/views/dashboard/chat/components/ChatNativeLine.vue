<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import Megaphone from '~icons/nnz/megaphone';

import type { ChatLine } from '@/api/chat';
import UserName from '@/components/layout/UserName.vue';
import { keysOf, oneOf } from '@/lib/array';
import { lineHeadClass, shownNameColor, type ChatDisplay } from '../chatDisplay';
import { announcementTones, type LineTone } from '../lineTone';
import ChatLineFrame from './ChatLineFrame.vue';
import ChatSourceAvatar from './ChatSourceAvatar.vue';

// An announcement reads as the chatter's message with an "Announcement" header; its Twitch color becomes
// the tint behind the line.
const props = defineProps<{ line: ChatLine; display: ChatDisplay }>();
const { t, te } = useI18n();

const isAnnouncement = computed(() =>
  props.line.kind === 'notice' &&
  (props.line.noticeType === 'announcement' || props.line.noticeType === 'shared_chat_announcement'));

const tone = computed<LineTone>(() => {
  if (!isAnnouncement.value)
    return 'neutral';

  return announcementTones[oneOf(keysOf(announcementTones), props.line.announcementColor ?? undefined) ?? 'PRIMARY'];
});

const nameColor = computed<string | undefined>(() =>
  shownNameColor(props.line.color, props.display.nameColors));

const noticeTitle = computed(() => {
  if (props.line.kind === 'held') {
    const key = `dashboard.chat.native.held.${props.line.heldStatus ?? 'held'}`;

    return te(key)
      ? t(key)
      : t('dashboard.chat.native.held.unknown');
  }

  if (props.line.kind === 'moderation')
    return t(`dashboard.chat.native.moderation.${props.line.noticeType ?? 'chat_clear'}`, {
      name: props.line.displayName,
    });

  const type = props.line.noticeType?.replace(/^shared_chat_/, '') ?? 'unknown';
  const key = `dashboard.chat.native.notice.${type}`;

  return te(key)
    ? t(key)
    : t('dashboard.chat.native.notice.unknown');
});
</script>

<template>
  <ChatLineFrame
    :data-line-id="line.id"
    :data-native-kind="line.kind"
    :data-announcement-color="isAnnouncement ? line.announcementColor ?? 'PRIMARY' : undefined"
    :display="display"
    :timestamp="line.timestamp"
    :tone="tone"
  >
    <template v-if="isAnnouncement" #icon>
      <Megaphone class="size-4" />
    </template>
    <template #label>
      {{ noticeTitle }}
    </template>
    <template #meta>
      <ChatSourceAvatar
        v-if="line.sourceChannelName"
        :name="line.sourceChannelName"
        :avatar-url="line.sourceChannelAvatarUrl"
      />
    </template>
    <p v-if="isAnnouncement" class="wrap-anywhere">
      <span v-if="line.displayName" data-line-head :class="lineHeadClass[display.rows]">
        <UserName
          :user-id="line.userId"
          :platform="line.provider"
          :name="line.displayName"
          :style="{ color: nameColor }"
        />
        <span
          v-if="display.pronouns && line.pronouns"
          data-pronouns
          class="flex-none text-xs text-muted-foreground"
        >{{ line.pronouns }}</span>
      </span>
      <span>{{ line.message }}</span>
    </p>
    <template v-else>
      <p v-if="line.kind === 'notice' && line.systemText" class="wrap-anywhere">
        {{ line.systemText }}
      </p>
      <p v-if="line.message" class="wrap-anywhere">
        {{ line.message }}
      </p>
    </template>
  </ChatLineFrame>
</template>
