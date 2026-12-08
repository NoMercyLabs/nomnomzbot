<!--
  Redemption alert
  A card for each channel point redemption, one at a time. The bot plays the chosen sound itself.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .card and change min-width from 280px to 480px.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-edge, --nnz-scale and --nnz-m-top.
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
  anchor: field.select('top', {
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
  rewards: field.json<string[]>([], {
    label: 'Reward filter',
    help: 'Optional list of reward ids to show (JSON array); blank shows all.',
    section: 'Content',
  }),
  textTemplate: field.text('', {
    label: 'Text template',
    help: 'Optional override for the popup copy.',
    section: 'Content',
  }),
  durationMs: field.number(6000, {
    label: 'On-screen time (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  soundClipId: field.text('', {
    label: 'Alert sound',
    help: 'Plays this clip from your Sound Clips library every time the alert fires. Enter the clip\'s id or name. Leave blank and the alert stays silent.',
    section: 'Behavior',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

interface Card {
  user: string;
  reward: string;
  cost: number;
  input: string;
  avatarUrl: string;
}

const SHORTEST_SHOW_MS = 1000;
const FADE_MS = 400;

const queue: Card[] = [];
const current = ref<Card>();
const visible = ref(false);
const cardKey = ref(0);
let timer: number | undefined;

/** No chosen rewards means every reward. A reward is chosen by its id or its title. */
function isChosen(redemption: NnzWidgetEventMap['reward_redeemed']): boolean {
  return settings.rewards.length === 0 ||
    settings.rewards.includes(redemption.rewardId) ||
    settings.rewards.includes(redemption.rewardTitle);
}

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function headline(card: Card): string {
  const template = settings.textTemplate || '{user} redeemed {reward}!';

  return template
    .replaceAll('{user}', () => card.user)
    .replaceAll('{reward}', () => card.reward)
    .replaceAll('{cost}', String(card.cost))
    .replaceAll('{input}', () => card.input);
}

function enter(): void {
  visible.value = true;
}

/** The same timer waits for the end of the card and then for its fade, so an unmount stops both. */
function leave(): void {
  visible.value = false;
  timer = window.setTimeout(showNext, FADE_MS);
}

function showNext(): void {
  current.value = queue.shift();

  if (!current.value) return;

  cardKey.value += 1;
  visible.value = false;
  requestAnimationFrame(enter);
  timer = window.setTimeout(leave, Math.max(SHORTEST_SHOW_MS, settings.durationMs));
}

function onRedeemed(redemption: NnzWidgetEventMap['reward_redeemed']): void {
  if (!isChosen(redemption)) return;

  queue.push({
    user: redemption.userDisplayName || 'Someone',
    reward: redemption.rewardTitle || 'a reward',
    cost: redemption.cost || 0,
    input: redemption.userInput || '',
    avatarUrl: redemption.avatarUrl || '',
  });

  if (!current.value) {
    showNext();
  }
}

onMounted(() => {
  NomNomz.on('reward_redeemed', onRedeemed);
});

onUnmounted(() => {
  window.clearTimeout(timer);
  NomNomz.off('reward_redeemed', onRedeemed);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-redemption" :data-anchor="settings.anchor">
    <div v-if="current" :key="cardKey" class="nnz-pill nnz-tilt card" :class="{ show: visible }">
      <span class="nnz-face" />
      <img v-if="current.avatarUrl" class="nnz-avatar" :src="sized(current.avatarUrl, 44)" alt="">
      <div class="body">
        <div class="nnz-title">{{ headline(current) }}</div>
        <div v-if="current.cost > 0" class="nnz-sub">{{ current.cost }} points</div>
        <div v-if="current.input" class="nnz-sub input">&ldquo;{{ current.input }}&rdquo;</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.nnz-redemption {
  pointer-events: none;
}
.card {
  min-width: 280px;
  max-width: 600px;
  opacity: 0;
  transform: translateY(-18px) scale(0.96);
  transition: opacity var(--nnz-out) ease-in, transform var(--nnz-in) var(--nnz-ease);
}
.card.show {
  opacity: 1;
  transform: translateY(0) scale(1);
}
.body {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.input {
  font-style: italic;
  word-break: break-word;
}
</style>
