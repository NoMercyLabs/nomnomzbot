<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The menu of one chat line. A finger opens it beside the pressed spot, never under itself (Stoney 2026-12-23: "I
// should not be almost ban someone by accident"), and the item closest to the finger, the first or the last, does no
// harm. Without a `trigger` slot an unseen button covers the whole row, for the keyboard and a screen reader.
import Clock from '~icons/nnz/clock';
import EmailReply from '~icons/nnz/email-reply';
import FileCopy from '~icons/nnz/file-copy';
import StopSign from '~icons/nnz/stop-sign';
import Trash from '~icons/nnz/trash';
import UserCircle from '~icons/nnz/user-circle';

import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuSub,
  DropdownMenuSubContent,
  DropdownMenuSubTrigger,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { TIMEOUT_LENGTHS } from '@/lib/time';

import type { PressAnchor } from '../pressAnchor';

defineProps<{
  // Where the finger pressed; without it the menu opens at its trigger.
  anchor?: PressAnchor;
  name: string;
  canReply: boolean;
  canTimeout: boolean;
  canDelete: boolean;
  canOpenProfile: boolean;
}>();

const emit = defineEmits<{
  reply: [];
  copy: [];
  timeout: [seconds: number];
  remove: [];
  ban: [];
  profile: [];
}>();

const open = defineModel<boolean>('open', { required: true });

// Delete and Ban sit in this list: a finger gets rows tall enough to hit the one it means.
const FINGER_ROWS = 'pointer-coarse:**:[[role=menuitem]]:min-h-11';
</script>

<template>
  <DropdownMenu v-model:open="open">
    <slot name="trigger">
      <DropdownMenuTrigger as-child>
        <button
          type="button"
          data-line-menu
          class="pointer-events-none absolute inset-0 rounded-[inherit] focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset"
          :aria-label="$t('dashboard.chat.line.actions', { name })"
        />
      </DropdownMenuTrigger>
    </slot>
    <DropdownMenuContent
      :side="anchor?.side"
      :align="anchor ? 'center' : 'end'"
      :reference="anchor?.reference"
      :side-offset="anchor ? 8 : 4"
      :collision-padding="8"
      :class="FINGER_ROWS"
    >
      <DropdownMenuItem v-if="canReply" data-line-action="reply" @select="emit('reply')">
        <EmailReply aria-hidden="true" />
        {{ $t('dashboard.chat.reply.tip') }}
      </DropdownMenuItem>
      <DropdownMenuItem data-line-action="copy" @select="emit('copy')">
        <FileCopy aria-hidden="true" />
        {{ $t('dashboard.chat.line.copy') }}
      </DropdownMenuItem>
      <DropdownMenuSeparator v-if="canTimeout || canDelete" />
      <DropdownMenuSub v-if="canTimeout">
        <DropdownMenuSubTrigger data-line-action="timeout">
          <Clock aria-hidden="true" />
          {{ $t('dashboard.chat.timeout.tip') }}
        </DropdownMenuSubTrigger>
        <DropdownMenuSubContent :collision-padding="8" :class="FINGER_ROWS">
          <DropdownMenuItem
            v-for="seconds in TIMEOUT_LENGTHS"
            :key="seconds"
            :data-timeout-length="seconds"
            @select="emit('timeout', seconds)"
          >
            {{ $t(`dashboard.chat.lengths.${seconds}`) }}
          </DropdownMenuItem>
        </DropdownMenuSubContent>
      </DropdownMenuSub>
      <DropdownMenuItem v-if="canDelete" data-line-action="delete" @select="emit('remove')">
        <Trash aria-hidden="true" />
        {{ $t('dashboard.chat.delete.label') }}
      </DropdownMenuItem>
      <DropdownMenuItem
        v-if="canTimeout"
        data-line-action="ban"
        variant="destructive"
        @select="emit('ban')"
      >
        <StopSign aria-hidden="true" />
        {{ $t('dashboard.chat.ban.tip') }}
      </DropdownMenuItem>
      <DropdownMenuSeparator v-if="canOpenProfile" />
      <DropdownMenuItem v-if="canOpenProfile" data-line-action="profile" @select="emit('profile')">
        <UserCircle aria-hidden="true" />
        {{ $t('dashboard.chat.line.profileTip') }}
      </DropdownMenuItem>
    </DropdownMenuContent>
  </DropdownMenu>
</template>
