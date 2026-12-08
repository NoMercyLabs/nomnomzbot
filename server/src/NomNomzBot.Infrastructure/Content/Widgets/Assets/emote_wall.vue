<!--
  Emote wall
  The emotes from chat fly across the screen.

  Have fun making changes to this file and make it your own!

  Try this first: pick the pop animation in the settings. Then find nnz-pop in the style part at the bottom
                  and change scale(1.3) to scale(3).
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  density: field.number(30, {
    label: 'Density',
    section: 'Behavior',
    min: 1,
    max: 100,
    step: 1,
  }),
  size: field.number(48, {
    label: 'Emote size (px)',
    section: 'Appearance',
    min: 8,
    max: 128,
    step: 1,
  }),
  animation: field.select('float', {
    float: 'Float up',
    rain: 'Rain down',
    pop: 'Pop up',
    burst: 'Burst from the middle',
    bounce: 'Bounce',
    wave: 'Wave across',
  }, {
    label: 'Animation',
    section: 'Appearance',
  }),
  providers: field.multiselect([], {
    twitch: 'Twitch',
    bttv: 'BetterTTV',
    ffz: 'FrankerFaceZ',
    '7tv': '7TV',
  }, {
    label: 'Emote providers',
    section: 'Content',
  }),
});

interface FlyingEmote {
  id: number;
  url: string;
  width: number;
  style: Record<string, string>;
}

/** A burst throws each emote out from the middle, so it sways much wider. */
const BURST_SWAY = 900;
const SWAY = 120;

const emotes = ref<FlyingEmote[]>([]);
const removeTimers = new Set<number>();
let lastId = 0;

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function between(lowest: number, highest: number): number {
  return Math.round(lowest + Math.random() * (highest - lowest));
}

/** No chosen providers means every provider. */
function isAllowed(emote: NnzChatEmoteDto): boolean {
  const provider = (emote.provider || 'twitch').toLowerCase();

  return !settings.providers.length || settings.providers.some((chosen) => chosen === provider);
}

function urlsOf(fragment: NnzChatFragmentDto): Record<string, string> {
  if (fragment.type === 'cheermote')
    return fragment.cheermote?.urls ?? {};

  return fragment.type === 'emote' && fragment.emote && isAllowed(fragment.emote)
    ? fragment.emote.urls
    : {};
}

function remove(id: number): void {
  emotes.value = emotes.value.filter((emote) => emote.id !== id);
}

function spawn(url: string): void {
  if (emotes.value.length >= Math.max(1, settings.density)) return;

  const id = ++lastId;
  const width = between(settings.size * 0.75, settings.size * 1.25);
  const flightMs = between(4000, 7000);

  const sway = settings.animation === 'burst'
    ? BURST_SWAY
    : SWAY;

  emotes.value.push({
    id,
    url,
    width,
    style: {
      left: `${between(2, 94)}vw`,
      '--top': `${between(5, 85)}vh`,
      width: `${width}px`,
      animationDuration: `${flightMs}ms`,
      '--drift': `${between(-sway / 2, sway / 2)}px`,
    },
  });

  const timer = window.setTimeout(() => {
    removeTimers.delete(timer);
    remove(id);
  }, flightMs);

  removeTimers.add(timer);
}

function onChat(message: NnzWidgetEventMap['ChatMessage']): void {
  for (const fragment of message.fragments ?? []) {
    const urls = urlsOf(fragment);
    const url = urls['2'] || urls['3'] || urls['1'];

    if (url) {
      spawn(url);
    }
  }
}

onMounted(() => {
  NomNomz.on('ChatMessage', onChat);
});

onUnmounted(() => {
  removeTimers.forEach((timer) => window.clearTimeout(timer));
  NomNomz.off('ChatMessage', onChat);
});
</script>

<template>
  <div class="nnz-widget nnz-emotewall" :class="`anim-${settings.animation}`">
    <img
      v-for="emote in emotes"
      :key="emote.id"
      class="emote"
      :src="sized(emote.url, emote.width)"
      alt=""
      :style="emote.style"
    >
  </div>
</template>

<style scoped>
.nnz-emotewall {
  position: fixed;
  inset: 0;
  overflow: hidden;
  pointer-events: none;
}
.emote {
  position: absolute;
  height: auto;
  will-change: transform, opacity;
  animation-timing-function: linear;
  animation-fill-mode: forwards;
}
.anim-float .emote {
  bottom: -80px;
  animation-name: nnz-float;
}
.anim-rain .emote {
  top: -80px;
  animation-name: nnz-rain;
}
/* pop: appears in place, swells, then fades. */
.anim-pop .emote {
  top: var(--top);
  animation-name: nnz-pop;
  animation-timing-function: cubic-bezier(0.2, 0.9, 0.3, 1.4);
}
/* burst: thrown out from the middle of the screen. */
.anim-burst .emote {
  top: calc(50 * var(--nnz-vh, 1vh));
  left: calc(50 * var(--nnz-vw, 1vw)) !important;
  animation-name: nnz-burst;
  animation-timing-function: cubic-bezier(0.1, 0.7, 0.3, 1);
}
/* bounce: drops in and bounces on the bottom edge. */
.anim-bounce .emote {
  top: -80px;
  animation-name: nnz-bounce;
}
/* wave: swims across the screen from left to right in a wave. */
.anim-wave .emote {
  top: var(--top);
  left: -80px !important;
  animation-name: nnz-wave;
}
@keyframes nnz-pop {
  0% { transform: scale(0); opacity: 0; }
  15% { transform: scale(1.3); opacity: 1; }
  25% { transform: scale(1); }
  80% { transform: scale(1); opacity: 1; }
  100% { transform: scale(0.6); opacity: 0; }
}
@keyframes nnz-burst {
  0% { transform: translate(0, 0) scale(0.2) rotate(0deg); opacity: 0; }
  10% { opacity: 1; }
  80% { opacity: 1; }
  100% { transform: translate(var(--drift, 0px), calc(var(--drift, 0px) * -0.6)) scale(1.2) rotate(360deg); opacity: 0; }
}
@keyframes nnz-bounce {
  0% { transform: translateY(0); opacity: 1; animation-timing-function: ease-in; }
  35% { transform: translateY(calc(100 * var(--nnz-vh, 1vh) - 20px - 100%)); animation-timing-function: ease-out; }
  50% { transform: translateY(calc(70 * var(--nnz-vh, 1vh) - 100%)); animation-timing-function: ease-in; }
  65% { transform: translateY(calc(100 * var(--nnz-vh, 1vh) - 20px - 100%)); animation-timing-function: ease-out; }
  75% { transform: translateY(calc(88 * var(--nnz-vh, 1vh) - 100%)); animation-timing-function: ease-in; }
  85% { transform: translateY(calc(100 * var(--nnz-vh, 1vh) - 20px - 100%)); opacity: 1; }
  100% { transform: translateY(calc(100 * var(--nnz-vh, 1vh) - 20px - 100%)); opacity: 0; }
}
@keyframes nnz-wave {
  0% { transform: translate(0, 0); }
  25% { transform: translate(calc(27 * var(--nnz-vw, 1vw)), -40px); }
  50% { transform: translate(calc(54 * var(--nnz-vw, 1vw)), 0); }
  75% { transform: translate(calc(81 * var(--nnz-vw, 1vw)), 40px); }
  100% { transform: translate(calc(100 * var(--nnz-vw, 1vw) + 160px), 0); }
}
@keyframes nnz-float {
  0% { transform: translate(0, 0) rotate(-6deg); opacity: 0; }
  10% { opacity: 1; }
  85% { opacity: 1; }
  100% { transform: translate(var(--drift, 0px), calc(-100 * var(--nnz-vh, 1vh) - 160px)) rotate(6deg); opacity: 0; }
}
@keyframes nnz-rain {
  0% { transform: translate(0, 0) rotate(6deg); opacity: 0; }
  10% { opacity: 1; }
  85% { opacity: 1; }
  100% { transform: translate(var(--drift, 0px), calc(100 * var(--nnz-vh, 1vh) + 160px)) rotate(-6deg); opacity: 0; }
}
</style>
