<!--
  Lucky Feather
  Who holds the Lucky Feather, with a banner each time somebody steals it.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .avatar and change width and height from 32px to 64px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  idleText: field.text('The feather is hidden…', { section: 'content' }),
  stolenTemplate: field.text('', { section: 'content' }),
  bannerDurationMs: field.number(5000, {
    section: 'behaviour',
    min: 0,
    step: 100,
  }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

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
  <div class="nnz-widget nnz-placed nnz-feather" :data-anchor="shared.anchor">
    <div class="nnz-pill nnz-tilt banner" :class="{ show: bannerVisible }">
      <span class="nnz-face" />
      <span class="nnz-title">{{ bannerText }}</span>
    </div>
    <div v-if="holder" class="nnz-pill holder-card">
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
  gap: 12px;
}
.banner {
  opacity: 0;
  translate: 0 8px;
  transition: opacity var(--nnz-out) ease, translate var(--nnz-in) var(--nnz-ease);
}
.banner.show {
  opacity: 1;
  translate: 0 0;
}
.banner .nnz-title {
  font-size: 20px;
}
.avatar {
  width: 32px;
  height: 32px;
}
.badge {
  font-size: 20px;
  line-height: 1;
}
.name {
  font-weight: 800;
}
.holds {
  font-size: 13px;
}
.idle {
  font-size: 13px;
}
</style>
