<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import {
  siDiscord,
  siKick,
  siPatreon,
  siTwitch,
  siX,
  siYoutube,
  type SimpleIcon,
} from 'simple-icons';
import { computed } from 'vue';

import buymeacoffee from '@/assets/brands/buymeacoffee.png';
import donordrive from '@/assets/brands/donordrive.svg';
import fourthwallBlack from '@/assets/brands/fourthwall-black.svg';
import fourthwallWhite from '@/assets/brands/fourthwall-white.svg';
import google from '@/assets/brands/google.svg';
import kick from '@/assets/brands/kick.svg';
import kofi from '@/assets/brands/kofi.png';
import obs from '@/assets/brands/obs.svg';
import pally from '@/assets/brands/pally.svg';
import shopify from '@/assets/brands/shopify.svg';
import spotifyBlack from '@/assets/brands/spotify-black.svg';
import spotifyWhite from '@/assets/brands/spotify-white.svg';
import streamelements from '@/assets/brands/streamelements.svg';
import streamlabs from '@/assets/brands/streamlabs.svg';
import tipeee from '@/assets/brands/tipeee.svg';
import treatstream from '@/assets/brands/treatstream.ico';
import twitch from '@/assets/brands/twitch.svg';
import youtube from '@/assets/brands/youtube.png';

// light: the file for the light theme, when the brand has one. tile: a white square behind a dark logo.
interface Artwork {
  file: string;
  light?: string;
  tile?: boolean;
}

// mono: on a filled button the brand color fights the button color, so the logo takes the text color.
const props = defineProps<{ platform: string; mono?: boolean }>();

// The brands' own files, never edited; Google's is cropped to the G, without the button around it.
// Spotify allows its green only on pure black or white.
const artworks: Readonly<Record<string, Artwork>> = {
  twitch: { file: twitch },
  kick: { file: kick },
  youtube: { file: youtube },
  google: { file: google },
  spotify: { file: spotifyWhite, light: spotifyBlack },
  obs: { file: obs },
  shopify: { file: shopify },
  kofi: { file: kofi },
  buymeacoffee: { file: buymeacoffee },
  streamlabs: { file: streamlabs },
  streamelements: { file: streamelements },
  fourthwall: { file: fourthwallWhite, light: fourthwallBlack },
  tipeee: { file: tipeee },
  pally: { file: pally },
  donordrive: { file: donordrive, tile: true },
  treatstream: { file: treatstream },
};

// 'twitter' is the key the bot sends in /auth/providers; 'x' is the name the pages use.
const logos: Readonly<Record<string, SimpleIcon>> = {
  twitch: siTwitch,
  kick: siKick,
  youtube: siYoutube,
  twitter: siX,
  x: siX,
  discord: siDiscord,
  patreon: siPatreon,
};
const logo = computed(() => logos[props.platform]);
const artwork = computed(() =>
  props.mono && logo.value
    ? undefined
    : artworks[props.platform],
);

// A black brand (X, Patreon) would vanish on the dark theme, so it takes the text color.
const fill = computed(() => {
  const hex = logo.value?.hex ?? '000000';

  return props.mono || hex === '000000'
    ? 'currentColor'
    : `#${hex}`;
});
</script>

<template>
  <!-- The text beside it names the platform, so the logo is decoration for screen readers. -->
  <svg v-if="artwork" viewBox="0 0 24 24" aria-hidden="true">
    <rect v-if="artwork.tile"
          width="24"
          height="24"
          rx="5"
          fill="white"
    />
    <image
      :href="artwork.file"
      :x="artwork.tile ? 3 : 0"
      :y="artwork.tile ? 3 : 0"
      :width="artwork.tile ? 18 : 24"
      :height="artwork.tile ? 18 : 24"
      :class="artwork.light ? 'hidden dark:block' : undefined"
    />
    <image
      v-if="artwork.light"
      :href="artwork.light"
      width="24"
      height="24"
      class="dark:hidden"
    />
  </svg>
  <svg v-else-if="logo" viewBox="0 0 24 24" :fill="fill" aria-hidden="true">
    <path :d="logo.path" />
  </svg>
</template>
