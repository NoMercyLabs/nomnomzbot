<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Connect button on a YouTube request that waits for the Music Player page in OBS. It opens the same setup
// dialog as the OBS page's Music Player row. Someone who cannot read the overlays sees no button.
import { useI18n } from 'vue-i18n';

import ObsSetupAction from '@/views/dashboard/overlays/components/ObsSetupAction.vue';
import { MUSIC_PLAYER_KEY, useMusicPlayerOverlay } from './useMusicPlayerOverlay';

withDefaults(defineProps<{ primary?: boolean }>(), { primary: false });

const { t } = useI18n();
const { player } = useMusicPlayerOverlay();
</script>

<template>
  <ObsSetupAction
    v-if="player?.widget.overlayUrl"
    data-music-player-connect
    :title="t('dashboard.music.queue.musicPlayer')"
    :setup="player.widget.obsSetup"
    :connected="player.widget.isAttached"
    :expected="player.widget.isEnabled"
    :primary="primary"
    :place-key="MUSIC_PLAYER_KEY"
    :resolve-address="async () => player?.widget.overlayUrl"
  />
</template>
