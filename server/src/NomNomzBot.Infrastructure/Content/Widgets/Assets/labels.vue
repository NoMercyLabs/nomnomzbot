<!--
  Label
  One live fact as a line of text: the latest follower, the sub count or the top cheerer, for example.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .value and add a line under it: font-size: 3rem;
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
  anchor: field.select('bottom-left', {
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
  label: field.select('latest_follower', {
    latest_follower: 'Latest follower',
    follower_count: 'Follower count',
    latest_sub: 'Latest subscriber',
    sub_count: 'Subscriber count',
    member_count: 'YouTube member count',
    youtube_sub_count: 'YouTube subscriber count',
    top_cheerer: 'Top cheerer',
  }, {
    label: 'Stat',
    section: 'Content',
  }),
  formatString: field.text('', {
    label: 'Format string',
    help: 'Optional; use {value} as the placeholder.',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const TEST_SHOW_MS = 8000;

const COUNT_OF = {
  followers: 'follower_count',
  subs: 'sub_count',
  members: 'member_count',
  youtube_subs: 'youtube_sub_count',
} as const satisfies Record<string, typeof settings.label>;

const COUNT_LABELS: Readonly<Record<string, typeof settings.label | undefined>> = COUNT_OF;

/** The tracked value: a name, or a count as text. */
const value = ref('');
const counts = { followers: 0, subs: 0 };
const cheered = new Map<string, number>();
let valueBeforeTest = '';
let testTimer: number | undefined;

const display = computed(() => {
  if (!value.value)
    return '—';

  return settings.formatString
    ? settings.formatString.replaceAll('{value}', value.value)
    : value.value;
});

/** Sets the value when the streamer picked this label. */
function show(label: typeof settings.label, text: string): void {
  if (settings.label === label && text) {
    stopTest();
    value.value = text;
  }
}

function endTest(): void {
  value.value = valueBeforeTest;
  testTimer = undefined;
}

/** A real value wins over a test that still shows. */
function stopTest(): void {
  if (testTimer === undefined) return;

  window.clearTimeout(testTimer);
  endTest();
}

/** A test from the dashboard shows its name for a short time, then the real value comes back. */
function showTest(label: typeof settings.label, name: string): void {
  if (settings.label !== label || !name) return;

  if (testTimer === undefined) {
    valueBeforeTest = value.value;
  }

  value.value = name;
  window.clearTimeout(testTimer);
  testTimer = window.setTimeout(endTest, TEST_SHOW_MS);
}

function count(metric: keyof typeof counts, amount: number): void {
  counts[metric] += amount;
  show(COUNT_OF[metric], String(counts[metric]));
}

function topCheerer(): string {
  const most = Math.max(...cheered.values());

  return [...cheered.keys()].find((name) => cheered.get(name) === most) ?? '';
}

function onFollow(follow: NnzWidgetEventMap['follow'], _type: string, meta?: NnzEventMeta): void {
  if (meta?.test) {
    showTest('latest_follower', follow.displayName);

    return;
  }

  show('latest_follower', follow.displayName);
  count('followers', 1);
}

function onSub(sub: NnzWidgetEventMap['subscription'], _type: string, meta?: NnzEventMeta): void {
  if (meta?.test) {
    showTest('latest_sub', sub.displayName);

    return;
  }

  show('latest_sub', sub.displayName);
  count('subs', 1);
}

function onResub(resub: NnzWidgetEventMap['resub'], _type: string, meta?: NnzEventMeta): void {
  const showName = meta?.test
    ? showTest
    : show;

  showName('latest_sub', resub.displayName);
}

function onGift(gift: NnzWidgetEventMap['gift'], _type: string, meta?: NnzEventMeta): void {
  if (!meta?.test) {
    count('subs', Math.max(1, gift.count || 1));
  }
}

/** A Kick gift and a Super Chat come in as a cheer too, but they are not bits. No platform means Twitch. */
function onCheer(cheer: NnzWidgetEventMap['cheer'], _type: string, meta?: NnzEventMeta): void {
  if ((cheer.provider || 'twitch') !== 'twitch') return;

  if (meta?.test || settings.label !== 'top_cheerer' || !cheer.displayName) return;

  if (cheer.leaderboardHidden) {
    // Set directly: with nobody else left, the hidden name must still go.
    cheered.delete(cheer.displayName);
    value.value = topCheerer();

    return;
  }

  cheered.set(cheer.displayName, (cheered.get(cheer.displayName) ?? 0) + (cheer.bits || 0));
  show('top_cheerer', topCheerer());
}

/** The real total, which also comes after a reload. The count goes on from there. */
function onTotal(
  total: NnzWidgetEventMap['count'] | NnzWidgetEventMap['goal'],
  _type: string,
  meta?: NnzEventMeta,
): void {
  if (COUNT_LABELS[total.metric] !== settings.label || !Number.isFinite(total.value)) return;

  if (meta?.test) {
    showTest(settings.label, String(total.value));

    return;
  }

  stopTest();

  if (total.metric === 'followers' || total.metric === 'subs') {
    counts[total.metric] = total.value;
  }

  value.value = String(total.value);
}

/** A goal never counts members or YouTube subscribers; only a count event does. */
function onGoal(goal: NnzWidgetEventMap['goal'], type: string, meta?: NnzEventMeta): void {
  if (goal.metric !== 'members' && goal.metric !== 'youtube_subs') {
    onTotal(goal, type, meta);
  }
}

onMounted(() => {
  NomNomz.on('follow', onFollow);
  NomNomz.on('subscription', onSub);
  NomNomz.on('resub', onResub);
  NomNomz.on('gift', onGift);
  NomNomz.on('cheer', onCheer);
  NomNomz.on('goal', onGoal);
  NomNomz.on('count', onTotal);
});

onUnmounted(() => {
  window.clearTimeout(testTimer);
  NomNomz.off('follow', onFollow);
  NomNomz.off('subscription', onSub);
  NomNomz.off('resub', onResub);
  NomNomz.off('gift', onGift);
  NomNomz.off('cheer', onCheer);
  NomNomz.off('goal', onGoal);
  NomNomz.off('count', onTotal);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-label" :data-anchor="settings.anchor">
    <span class="nnz-pill nnz-tilt nnz-enter"><span class="nnz-title value">{{ display }}</span></span>
  </div>
</template>

<style scoped>
.value {
  white-space: nowrap;
}
</style>
