<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import nmplayer from '@nomercy-entertainment/nomercy-video-player';
import { DesktopUiPlugin } from '@nomercy-entertainment/nomercy-video-player/plugins/desktop-ui';
import { TouchZonesPlugin } from '@nomercy-entertainment/nomercy-video-player/plugins/touch-zones';
import { TwitchPlugin } from '@nomercy-entertainment/nomercy-video-player/plugins/twitch';
import { onBeforeUnmount, onMounted, useId, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { servedOrigin } from '@/lib/botAddress';

const props = defineProps<{
  login: string;
  title: string;
  // The bot already knows when the channel is offline: no player is built for a stream that is not there.
  live: boolean;
  offlineLabel: string;
}>();

const { t } = useI18n();
const containerId = `nnz-stream-player-${useId()}`;
const proxyUrl = `${servedOrigin}/api/v1/stream/playlist`;

let player: ReturnType<typeof nmplayer> | null = null;

// Twitch's own player is the way out when this one cannot play the stream. The plugin remembers the choice.
const twitchPlayerSwitch = {
  id: 'twitch-player',
  label: () => t('dashboard.chat.player.twitchPlayer'),
  get: () => player?.getPlugin(TwitchPlugin)?.usesTwitchPlayer() ?? false,
  set: (chosen: boolean) => player?.getPlugin(TwitchPlugin)?.useTwitchPlayer(chosen),
};

function build(): void {
  const stream = {
    id: props.login,
    title: props.title,
    url: `https://www.twitch.tv/${props.login}`,
  };

  // Set before the plugins start: the menu reads the Twitch player choice while it is built.
  player = nmplayer(containerId);

  // As in the NoMercy app: on a touch screen a tap shows the controls, a double tap goes full screen.
  const disableClickToPause = window.matchMedia?.('(pointer: coarse)').matches ?? false;

  player
    .addPlugin(TwitchPlugin, { proxyUrl })
    .addPlugin(DesktopUiPlugin, { settingsItems: [twitchPlayerSwitch], disableClickToPause })
    .addPlugin(TouchZonesPlugin, { disableClickToPause })
    .setup({
      muted: true,
      autoPlay: true,
      disableClickToPause,
      playlist: [stream],
    });

  // `muted: true` silences only the video element. The player must know it too, or its slider never unmutes.
  void player.mute();
}

function dispose(): void {
  void player?.dispose();
  player = null;
}

function rebuild(): void {
  dispose();

  if (props.live) {
    build();
  }
}

// The player needs its element in the page: build after mount, never during setup.
onMounted(rebuild);

watch(() =>
  props.live, rebuild, { flush: 'post' });

onBeforeUnmount(dispose);
</script>

<template>
  <!-- From lg up the 16:9 box is never taller than the window under the page header (about 10.5rem). -->
  <div data-stream-player class="aspect-video w-full self-start overflow-hidden rounded-xl bg-muted lg:max-w-[calc((100svh-10.5rem)*16/9)]">
    <div v-if="live" :id="containerId" class="size-full" />
    <div v-else data-stream-offline class="flex size-full items-center justify-center p-4 text-center text-sm text-muted-foreground">
      {{ offlineLabel }}
    </div>
  </div>
</template>

<!-- The player caps its menus against the window, not against its own box, so a small player cut them off with no
     way to scroll. Its message also drew over an open menu. -->
<style>
[data-stream-player] .nomercyplayer .main-menu,
[data-stream-player] .nomercyplayer .sub-menu-content {
  max-height: 100%;
}

[data-stream-player] .nomercyplayer .main-scroll-container {
  min-height: 0;
  overscroll-behavior: contain;
}

[data-stream-player] .nomercyplayer:has(.menu-frame.open) .player-message {
  opacity: 0;
}

/* On a touch screen the tap that wakes the controls showed this button under the finger, and its click then
   paused the stream. Play and pause stay in the bottom bar. */
@media (pointer: coarse) {
  [data-stream-player] .nomercyplayer .center {
    display: none;
  }
}
</style>
