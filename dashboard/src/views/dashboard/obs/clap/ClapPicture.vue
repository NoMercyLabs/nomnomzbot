<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The recording as still pictures, from the moment of the clap in its sound. The person steps to the picture where
// the hands touch. `seconds` is the time of the picture on screen, null until one shows.
import { computed, ref, useTemplateRef } from 'vue';

import { Button } from '@/components/ui/button';
import ChevronLeft from '~icons/nnz/chevron-left';
import ChevronLeftDouble from '~icons/nnz/chevron-left-double';
import ChevronRight from '~icons/nnz/chevron-right';
import ChevronRightDouble from '~icons/nnz/chevron-right-double';

import type { ClapClip } from './readClapFile';

const props = defineProps<{ clip: ClapClip; framesPerSecond: number }>();

const seconds = defineModel<number | null>('seconds', { required: true });

const manyPictures = 10;

const backSteps = [
  { count: manyPictures, icon: ChevronLeftDouble },
  { count: 1, icon: ChevronLeft },
];

const forwardSteps = [
  { count: 1, icon: ChevronRight },
  { count: manyPictures, icon: ChevronRightDouble },
];

const player = useTemplateRef<HTMLVideoElement>('player');
const picture = ref(Math.floor(props.clip.clapSeconds * props.framesPerSecond));
const lastPicture = ref(picture.value);

// The time the browser reports is the time of the picture itself, so the number tells which one is on screen.
const shownPicture = computed(() =>
  seconds.value === null
    ? null
    : Math.round(seconds.value * props.framesPerSecond));

seconds.value = null;

function show(next: number): void {
  if (!player.value) return;

  picture.value = Math.max(0, Math.min(lastPicture.value, next));

  // The middle of a picture, so a rounded time never lands on the one before it.
  player.value.currentTime = (picture.value + 0.5) / props.framesPerSecond;
}

function step(count: number): void {
  show(picture.value + count);
}

function followPictures(video: HTMLVideoElement): void {
  if (!('requestVideoFrameCallback' in video)) return;

  video.requestVideoFrameCallback((_now, { mediaTime }) => {
    seconds.value = mediaTime;
    followPictures(video);
  });
}

function start(): void {
  if (!player.value) return;

  const pictures = Math.floor(player.value.duration * props.framesPerSecond);

  lastPicture.value = Math.max(0, pictures - 1);
  followPictures(player.value);
  show(picture.value);
}

// Not every browser reports the time of a picture; the asked time is right to within one picture.
function takeAskedTime(): void {
  const isReported = 'requestVideoFrameCallback' in HTMLVideoElement.prototype;

  if (!isReported || seconds.value === null) {
    seconds.value = picture.value / props.framesPerSecond;
  }
}

function stepByKey(event: KeyboardEvent): void {
  if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;

  event.preventDefault();

  const direction = event.key === 'ArrowLeft'
    ? -1
    : 1;

  step(event.shiftKey
    ? direction * manyPictures
    : direction);
}
</script>

<template>
  <div
    role="group"
    tabindex="0"
    data-step-focus
    :aria-label="$t('dashboard.obs.audio.delay.clap.picture.title')"
    class="flex flex-col gap-3 rounded-sm outline-none focus-visible:ring-2 focus-visible:ring-ring
      focus-visible:ring-offset-4 focus-visible:ring-offset-popover"
    @keydown="stepByKey"
  >
    <video
      ref="player"
      data-clap-video
      class="aspect-video w-full rounded-sm bg-muted object-contain"
      :src="clip.url"
      muted
      playsinline
      preload="auto"
      @loadedmetadata="start"
      @seeked="takeAskedTime"
    />
    <p aria-live="polite" data-clap-picture class="min-h-5 text-center font-medium tabular-nums">
      <template v-if="shownPicture !== null">
        {{ $t('dashboard.obs.audio.delay.clap.picture.number', { number: shownPicture }) }}
      </template>
    </p>
    <div class="grid grid-cols-4 gap-2">
      <Button
        v-for="{ count, icon } in backSteps"
        :key="count"
        type="button"
        variant="outline"
        class="[--button-height:44px]!"
        :data-clap-step="-count"
        :disabled="picture <= 0"
        :aria-label="$t('dashboard.obs.audio.delay.clap.picture.back', { count })"
        @click="step(-count)"
      >
        <component :is="icon" aria-hidden="true" />
        {{ count }}
      </Button>
      <Button
        v-for="{ count, icon } in forwardSteps"
        :key="count"
        type="button"
        variant="outline"
        class="[--button-height:44px]!"
        :data-clap-step="count"
        :disabled="picture >= lastPicture"
        :aria-label="$t('dashboard.obs.audio.delay.clap.picture.forward', { count })"
        @click="step(count)"
      >
        {{ count }}
        <component :is="icon" aria-hidden="true" />
      </Button>
    </div>
    <p class="text-sm text-muted-foreground pointer-coarse:hidden">
      {{ $t('dashboard.obs.audio.delay.clap.picture.keys') }}
    </p>
  </div>
</template>
