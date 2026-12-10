<!--
  Lucky Feather
  Who holds the Lucky Feather, with a banner each time somebody steals it.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .avatar and change width and height from 2.9rem to 5.8rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-edge, --nnz-m-top and the rem size.
const settings = NomNomz.defineSettings({
  overlayTheme: field.select('sticker', {
    sticker: 'Sticker (white card, bold outline)',
    ink: 'Ink (black pills, quiet)',
    print: 'Print (lime poster, halftone dots)',
    classic: 'Classic (dark see-through panel)',
  }, {
    label: 'Theme',
    help: 'The look of this widget. Pick the same theme on every widget for one matching set.',
    section: 'Appearance',
  }),
  anchor: field.select('bottom', {
    'top-left': 'Top left',
    top: 'Top',
    'top-right': 'Top right',
    left: 'Left',
    center: 'Center',
    right: 'Right',
    'bottom-left': 'Bottom left',
    bottom: 'Bottom',
    'bottom-right': 'Bottom right',
  }, {
    label: 'Position on screen',
    help: 'Which edge or corner of the browser source this overlay sticks to.',
    section: 'Layout',
  }),
  edgeOffset: field.number(4, {
    label: 'Distance from the edge (px)',
    help: 'The gap between the overlay and the edge it sticks to.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  scale: field.number(100, {
    label: 'Size (%)',
    help: 'Makes the whole overlay smaller or bigger. 100 is the normal size.',
    section: 'Layout',
    min: 50,
    max: 200,
    step: 5,
  }),
  marginTop: field.number(null, {
    label: 'Top margin (px)',
    help: 'The gap to the top edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginRight: field.number(null, {
    label: 'Right margin (px)',
    help: 'The gap to the right edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginBottom: field.number(null, {
    label: 'Bottom margin (px)',
    help: 'The gap to the bottom edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginLeft: field.number(null, {
    label: 'Left margin (px)',
    help: 'The gap to the left edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  idleText: field.text('The feather is hidden…', {
    label: 'Text while nobody holds it',
    section: 'Content',
  }),
  stolenTemplate: field.text('', {
    label: 'Steal banner text',
    help: 'Use {thief} and {victim}. Blank uses the built-in text.',
    section: 'Content',
  }),
  bannerDurationMs: field.number(5000, {
    label: 'Banner time (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

interface Group {
  [key: string]: NnzJsonValue;
}

interface Holder {
  name: string;
  avatarUrl: string;
  paint: Group;
}

const DEFAULT_BANNER_MS = 5000;
const SHORTEST_BANNER_MS = 1000;

const holder = ref<Holder>();
const bannerVisible = ref(false);
const bannerText = ref('');
const bannerKey = ref(0);
let bannerTimer: number | undefined;

/** A 7TV paint is a picture or a color behind the letters of the name. */
const nameStyle = computed(() => {
  const paint = holder.value?.paint ?? {};
  const image = textOf(paint.backgroundImage);
  const textShadow = textOf(paint.textShadow);

  return image
    ? {
        backgroundImage: image,
        backgroundClip: 'text',
        WebkitBackgroundClip: 'text',
        backgroundSize: 'cover',
        backgroundPosition: 'center',
        backgroundRepeat: 'no-repeat',
        color: 'transparent',
        textShadow,
      }
    : { color: textOf(paint.color), textShadow };
});

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function textOf(value: NnzJsonValue | undefined): string {
  return typeof value === 'string'
    ? value
    : '';
}

function groupOf(value: NnzJsonValue | undefined): Group {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? value
    : {};
}

/** The script sends the holder itself, so both ways to write a name are read. */
function holderOf(value: NnzJsonValue | undefined): Holder | undefined {
  const raw = groupOf(value);

  return raw.id
    ? {
        name: String(raw.displayName || raw.display_name || 'Someone'),
        avatarUrl: textOf(raw.avatarUrl ?? raw.image_url),
        paint: groupOf(raw.paint),
      }
    : undefined;
}

function bannerFor(thief: string, victim?: string): string {
  if (settings.stolenTemplate) {
    return settings.stolenTemplate
      .replaceAll('{thief}', () => thief)
      .replaceAll('{victim}', () =>
        victim ?? 'no one');
  }

  return victim === undefined
    ? `${thief} found the Feather!`
    : `${thief} stole the Feather from ${victim}!`;
}

function hideBanner(): void {
  bannerVisible.value = false;
}

function announce(text: string): void {
  const showMs = settings.bannerDurationMs || DEFAULT_BANNER_MS;

  bannerText.value = text;
  bannerVisible.value = true;
  // A new element per steal, so the entrance plays again instead of the text swapping in place.
  bannerKey.value += 1;
  window.clearTimeout(bannerTimer);
  bannerTimer = window.setTimeout(hideBanner, Math.max(SHORTEST_BANNER_MS, showMs));
}

/** After a reload the last steal comes again. It brings the holder back, without the banner. */
function onSteal(data: NnzJsonValue, _type: string, meta?: NnzEventMeta): void {
  const steal = groupOf(data);
  const next = holderOf(steal.newHolder);

  if (!next) return;

  holder.value = next;

  if (!meta?.replay) {
    const previous = holderOf(steal.previousHolder);

    announce(bannerFor(next.name, previous?.name));
  }
}

function onHide(): void {
  holder.value = undefined;
  hideBanner();
}

onMounted(() => {
  NomNomz.on('steal', onSteal);
  NomNomz.on('hide', onHide);
});

onUnmounted(() => {
  window.clearTimeout(bannerTimer);
  NomNomz.off('steal', onSteal);
  NomNomz.off('hide', onHide);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-feather" :data-anchor="settings.anchor">
    <div :key="bannerKey" class="nnz-pill nnz-tilt banner" :class="{ show: bannerVisible }">
      <span class="nnz-face" />
      <span class="nnz-title">{{ bannerText }}</span>
    </div>
    <div v-if="holder" :key="holder.name" class="nnz-pill holder-card">
      <img v-if="holder.avatarUrl" class="nnz-avatar avatar" :src="sized(holder.avatarUrl, 32)" alt="">
      <div v-else class="badge">&#129413;</div>
      <span class="name" :style="nameStyle">{{ holder.name }}</span>
      <span class="nnz-sub holds">holds the Feather</span>
    </div>
    <div v-else class="nnz-pill nnz-sub idle">{{ settings.idleText }}</div>
  </div>
</template>

<style scoped>
.nnz-feather {
  pointer-events: none;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.75rem;
}
.banner {
  opacity: 0;
  translate: 0 0.725rem;
  transition: opacity var(--nnz-out) ease, translate var(--nnz-in) var(--nnz-ease);
}
.banner.show {
  opacity: 1;
  translate: 0 0;
  animation: feather-land var(--nnz-in) var(--nnz-ease) both;
}
/* The new holder pops in after the banner lands. */
.holder-card {
  animation: feather-pop 420ms var(--nnz-ease) 180ms both;
}
@keyframes feather-land {
  0% {
    opacity: 0;
    scale: 1.25;
    translate: 0 -1.631rem;
  }
  60% {
    opacity: 1;
    scale: 0.96;
    translate: 0 0.181rem;
  }
  100% {
    scale: 1;
    translate: 0 0;
  }
}
@keyframes feather-pop {
  0% {
    opacity: 0;
    scale: 0.7;
  }
  70% {
    opacity: 1;
    scale: 1.06;
  }
  100% {
    scale: 1;
  }
}
@media (prefers-reduced-motion: reduce) {
  .banner.show,
  .holder-card {
    animation: none;
  }
}
.banner .nnz-title {
  font-size: 1.813rem;
}
.avatar {
  width: 2.9rem;
  height: 2.9rem;
}
.badge {
  font-size: 1.813rem;
  line-height: 1;
}
.name {
  font-weight: 800;
}
.holds {
  font-size: 1.178rem;
}
.idle {
  font-size: 1.178rem;
}
</style>
