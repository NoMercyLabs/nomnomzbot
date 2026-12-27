<!--
  Redemption alert
  A card for each channel point redemption, one at a time. The bot plays the chosen sound itself.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .card and change min-width from 25.375rem to 43.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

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

/** A group card has more than one viewer for the same reward and reads "A and 3 others". */
interface Card {
  users: string[];
  reward: string;
  cost: number;
  input: string;
  avatarUrl: string;
}

const SHORTEST_SHOW_MS = 1000;
const FADE_MS = 400;
/** At most this many cards wait; the oldest are dropped, so a burst ends within about a minute. */
const MAX_WAITING = 8;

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

function groupName(users: string[]): string {
  const others = users.length - 1;
  const first = users[0]!;

  if (others === 0)
    return first;

  const word = others === 1
    ? 'other'
    : 'others';

  return `${first} and ${others} ${word}`;
}

function headline(card: Card): string {
  const template = settings.textTemplate || '{user} redeemed {reward}!';

  return template
    .replaceAll('{user}', () =>
      groupName(card.users))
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

  const user = redemption.userDisplayName || 'Someone';
  const reward = redemption.rewardTitle || 'a reward';
  const group = queue.find((waiting) => waiting.reward === reward);

  if (group) {
    group.users.push(user);
  } else {
    queue.push({
      users: [user],
      reward,
      cost: redemption.cost || 0,
      input: redemption.userInput || '',
      avatarUrl: redemption.avatarUrl || '',
    });
  }

  if (queue.length > MAX_WAITING) {
    queue.shift();
  }

  if (!current.value) {
    showNext();
  }
}

/** A lockdown started: every card goes, whoever it is about. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  queue.splice(0, queue.length);

  if (current.value) {
    window.clearTimeout(timer);
    leave();
  }
}

onMounted(() => {
  NomNomz.on('reward_redeemed', onRedeemed);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  window.clearTimeout(timer);
  NomNomz.off('retract', onRetract);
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
/* The card lands like a sticker slapped on: it drops in big, squashes, wobbles around its tilt and settles. The
   picture bounces in a beat later and the points line slides in after it. Leaving, it lifts away and fades. */
.card {
  min-width: 25.375rem;
  max-width: 54.375rem;
  /* The face and the picture sit in the corner; the text stays in the middle. */
  align-items: flex-start;
  opacity: 0;
  translate: 0 -1.087rem;
  transition: opacity var(--nnz-out) ease-in, translate var(--nnz-out) ease-in;
}
.card.show {
  opacity: 1;
  translate: 0 0;
  animation: redeem-land 700ms var(--nnz-ease) both;
}
/* The picture is smaller than the face (44 to 52), so half the difference keeps both on one middle line. */
.card .nnz-avatar {
  margin-top: calc(4 * var(--nnz-u));
}
.card.show .nnz-avatar {
  animation: redeem-pop 520ms 160ms cubic-bezier(0.34, 1.56, 0.64, 1) both;
}
.card.show .nnz-sub {
  animation: redeem-slide 420ms 280ms var(--nnz-ease) both;
}
@keyframes redeem-land {
  0% { opacity: 0; scale: 1.35; translate: 0 -2.538rem; rotate: calc(var(--nnz-tilt, 0deg) - 8deg); }
  45% { opacity: 1; scale: 0.94; translate: 0 0.181rem; rotate: calc(var(--nnz-tilt, 0deg) + 3deg); }
  70% { scale: 1.03; rotate: calc(var(--nnz-tilt, 0deg) - 1.5deg); }
  100% { scale: 1; translate: 0 0; rotate: var(--nnz-tilt, 0deg); }
}
@keyframes redeem-pop {
  0% { scale: 0; rotate: -30deg; }
  100% { scale: 1; rotate: 0deg; }
}
@keyframes redeem-slide {
  0% { opacity: 0; translate: -0.906rem 0; }
  100% { opacity: 1; translate: 0 0; }
}
@media (prefers-reduced-motion: reduce) {
  .card.show,
  .card.show .nnz-avatar,
  .card.show .nnz-sub {
    animation: none;
  }
}
/* Ink's card is round around its round face: half the face, plus the gap to it. */
[data-nnz-theme='ink'] .card {
  --nnz-radius-pill: calc(26 * var(--nnz-u) + var(--nnz-pill-pad));
}
.body {
  align-self: center;
  display: flex;
  flex-direction: column;
  gap: 0.362rem;
  min-width: 0;
}
.input {
  font-style: italic;
  word-break: break-word;
}
</style>
