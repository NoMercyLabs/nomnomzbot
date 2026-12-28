<!--
  Alerts
  One card at a time for each follow, sub, cheer, raid, tip and more. A sticker lands at a random spot.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .card and change min-width from 25.375rem to 43.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import {
  computed,
  nextTick,
  onMounted,
  onUnmounted,
  ref,
  useTemplateRef,
  watch,
} from 'vue';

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
  edgeOffset: field.number(86, {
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
  events: field.multiselect(['follow', 'subscription', 'resub', 'gift', 'cheer', 'raid', 'supporter.tip', 'supporter.membership', 'supporter.merch', 'supporter.charity'], {
    follow: 'Follow',
    subscription: 'Subscription',
    resub: 'Resub',
    gift: 'Gift sub',
    cheer: 'Cheer',
    raid: 'Raid',
    'supporter.tip': 'Tip',
    'supporter.membership': 'Membership',
    'supporter.merch': 'Merch',
    'supporter.charity': 'Charity',
    voice_trigger: 'Voice trigger',
  }, {
    label: 'Alert types',
    section: 'Content',
  }),
  textTemplate: field.text('', {
    label: 'Text template',
    help: 'Optional override; blank uses the built-in copy.',
    section: 'Content',
  }),
  durationMs: field.number(6000, {
    label: 'On-screen time (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  stickerDurationMs: field.number(6000, {
    label: 'Sticker on-screen time (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  minBits: field.number(0, {
    label: 'Minimum bits',
    help: 'Only for Twitch bits. A Super Chat and a Kick gift always play.',
    section: 'Behavior',
    min: 0,
  }),
  minGiftCount: field.number(0, {
    label: 'Minimum gift count',
    section: 'Behavior',
    min: 0,
  }),
  minAmount: field.number(0, {
    label: 'Minimum supporter amount',
    section: 'Behavior',
    min: 0,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type AlertType = typeof settings.events[number];

interface Card {
  title: string;
  detail?: string;
  imageUrl?: string;
}

/** What every alert has in common, read from the fields its own event uses. */
interface Alert {
  user: string;
  /** The viewer as platform and id (see personKey); empty when the event has no id. */
  person: string;
  /** The bits, the gifted subs or the money, for the lowest amount and the {amount} in a text. */
  amount: number;
  money: string;
  /** What a Super Chat cost, as YouTube shows it; empty for every other event. */
  price: string;
  platform: string;
  tier: string;
  count: number;
  months: string;
  viewers: string;
  message: string;
  word: string;
  imageUrl: string;
}

interface Payload {
  [key: string]: NnzJsonValue;
}

const SHORTEST_SHOW_MS = 1000;
const FADE_MS = 400;
/** A smaller title is too small to read on stream, so a very long one wraps. */
const SMALLEST_TITLE_SHARE = 0.5;
/** A card is at most 70% wide, so its middle stays 35% from each side. */
const SIDE_MARGIN = 35;
const TOP_MARGIN = 12;

const TIERS: Readonly<Record<string, string | undefined>> = {
  1000: 'Tier 1',
  2000: 'Tier 2',
  3000: 'Tier 3',
};

type Words = (alert: Alert) => Card;

const CARDS = {
  follow: ({ user }) => ({ title: `${user} just followed!` }),
  subscription: ({ user, tier }) => ({ title: `${user} just subscribed!`, detail: tier }),
  resub: ({ user, months, tier }) => ({
    title: `${user} resubscribed!`,
    detail: `${months || 0} months ${tier}`.trim(),
  }),
  gift: ({ user, count, tier }) => ({
    title: `${user} gifted ${plural(count || 1, 'sub')}!`,
    detail: tier,
  }),
  cheer: ({ user, amount, imageUrl }) => ({ title: `${user} cheered ${amount} bits!`, imageUrl }),
  raid: ({ user, viewers }) => ({
    title: `${user} is raiding!`,
    detail: `${viewers || 0} viewers incoming`,
  }),
  'supporter.tip': ({ user, money, message }) => ({
    title: `${user} tipped ${money}`,
    detail: message,
  }),
  'supporter.membership': ({ user, tier, count }) => ({
    title: `${user} joined as a member!`,
    detail: [tier, count && `· ${count} mo`].filter(Boolean).join(' '),
  }),
  'supporter.merch': ({ user, count }) => ({
    title: `${user} bought merch!`,
    detail: count
      ? plural(count, 'item')
      : '',
  }),
  'supporter.charity': ({ user, money, message }) => ({
    title: `${user} donated ${money} to charity!`,
    detail: message,
  }),
  voice_trigger: ({ word, count, imageUrl }) => ({ title: `${word} (${count})`, imageUrl }),
} as const satisfies Record<AlertType, Words>;

/** The events a platform has its own words for. Every other event reads as in CARDS. */
const PLATFORM_CARDS: Readonly<Record<string, Partial<Record<AlertType, Words>> | undefined>> = {
  youtube: {
    subscription: ({ user, tier }) => ({ title: `${user} became a member!`, detail: tier }),
    resub: ({ user, months, tier }) => ({
      title: `${user} is still a member!`,
      detail: `${plural(Number(months), 'month')} ${tier}`.trim(),
    }),
    gift: ({ user, count, tier }) => ({
      title: `${user} gifted ${plural(count || 1, 'membership')}!`,
      detail: tier,
    }),
    cheer: ({ user, price, imageUrl }) => ({
      title: `${user} sent a ${superChat(price, imageUrl)}!`,
      imageUrl,
    }),
  },
  kick: {
    cheer: ({ user, amount }) => ({ title: `${user} sent ${plural(amount, 'Kick')}!` }),
  },
};

const ALERT_TYPES = Object.keys(CARDS);

/** One viewer behind a waiting card: the platform and id let a moderation retract drop it. */
interface Member {
  user: string;
  person: string;
}

/** A waiting card. A group card has more than one member and reads "A and 3 others". */
interface Queued {
  type: AlertType;
  alert: Alert;
  members: Member[];
  card: Card;
}

/** Only these kinds are grouped; a cheer or a tip always has its own card. */
const GROUPED_TYPES: readonly AlertType[] = ['follow', 'subscription'];
/** At most this many cards wait; the oldest are dropped, so a burst ends within about a minute. */
const MAX_WAITING = 8;

const queue: Queued[] = [];
const current = ref<Card>();
let currentPersons: string[] = [];
const visible = ref(false);
const cardKey = ref(0);
const spot = ref({ left: '50%', top: '12%' });
const titleElement = useTemplateRef('titleElement');
let timer: number | undefined;

/** A sticker has its own spot; every other card sits at the chosen place. */
const placement = computed(() =>
  current.value?.imageUrl
    ? { style: { ...spot.value, transform: 'translateX(-50%)' } }
    : { 'data-anchor': settings.anchor });

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function plural(count: number, word: string): string {
  return count === 1
    ? `1 ${word}`
    : `${count} ${word}s`;
}

function isAlertType(type: string): type is AlertType {
  return type in CARDS;
}

function textOf(value: NnzJsonValue | undefined): string {
  return String(value || '');
}

function numberOf(value: NnzJsonValue | undefined): number {
  return Number(value) || 0;
}

/** Only a sticker has a picture. */
function superChat(price: string, imageUrl: string): string {
  const name = imageUrl
    ? 'Super Sticker'
    : 'Super Chat';

  return price
    ? `${name} of ${price}`
    : name;
}

/** Twitch sends a number. A membership level already is a name, and Kick has one kind of sub. */
function tierText(platform: string, tier: string): string {
  return platform === 'kick'
    ? ''
    : TIERS[tier] ?? tier;
}

function wordsFor(type: AlertType, platform: string): Words {
  return PLATFORM_CARDS[platform]?.[type] ?? CARDS[type];
}

/** The amount of a tip comes in cents. */
function amountOf(type: AlertType, event: Payload): number {
  if (type === 'cheer')
    return numberOf(event.bits);

  return type === 'gift'
    ? numberOf(event.count)
    : numberOf(event.amountMinor) / 100;
}

/** Two people can have the same id on two platforms, so a person is the pair. No platform means Twitch. */
function personKey(platform: string, userId: string): string {
  return userId && `${platform || 'twitch'}:${userId}`;
}

function alertFrom(type: AlertType, event: Payload): Alert {
  const amount = amountOf(type, event);
  const platform = textOf(event.provider);

  const user = event.gifterDisplayName ||
    event.fromDisplayName ||
    event.supporterDisplayName ||
    event.displayName ||
    event.user;
  const userId = event.userId ?? event.fromUserId ?? event.gifterId;

  return {
    user: textOf(user) || 'Someone',
    person: personKey(platform, textOf(userId)),
    amount,
    money: `${amount.toFixed(2)} ${textOf(event.currency)}`.trim(),
    price: textOf(event.amountDisplay),
    platform,
    tier: tierText(platform, textOf(event.tier)),
    count: numberOf(event.count ?? event.quantity),
    months: String(event.months ?? ''),
    viewers: String(event.viewerCount ?? event.viewers ?? ''),
    message: textOf(event.messageText),
    word: textOf(event.word),
    imageUrl: textOf(event.stickerImageUrl ?? event.imageUrl),
  };
}

/**
 * The lowest bits, gifted subs or money keep small alerts away.
 * A Kick gift and a Super Chat are not bits, so they always play. No platform means Twitch.
 */
function isBigEnough(type: AlertType, { amount, platform }: Alert): boolean {
  if (type === 'cheer')
    return (platform || 'twitch') !== 'twitch' || amount >= settings.minBits;

  if (type === 'gift')
    return amount >= settings.minGiftCount;

  return !type.startsWith('supporter.') || amount >= settings.minAmount;
}

function fillTemplate(alert: Alert): string {
  return settings.textTemplate
    .replaceAll('{user}', () => alert.user)
    .replaceAll('{amount}', () =>
      alert.price || String(alert.amount))
    .replaceAll('{tier}', () => alert.tier)
    .replaceAll('{months}', alert.months)
    .replaceAll('{viewers}', alert.viewers);
}

/** A voice trigger has no user, so it never uses the streamer's own text. */
function cardFor(type: AlertType, alert: Alert): Card {
  return settings.textTemplate && type !== 'voice_trigger'
    ? { title: fillTemplate(alert) }
    : wordsFor(type, alert.platform)(alert);
}

function groupName(members: Member[]): string {
  const others = members.length - 1;

  const first = members[0]!.user;

  if (others === 0)
    return first;

  return `${first} and ${plural(others, 'other')}`;
}

function cardOfQueued(queued: Queued): Card {
  return cardFor(queued.type, { ...queued.alert, user: groupName(queued.members) });
}

/** A new YouTube member never joins a card that says "subscribed". */
function readsTheSame(waiting: Queued, type: AlertType, platform: string): boolean {
  return waiting.type === type &&
    wordsFor(type, waiting.alert.platform) === wordsFor(type, platform);
}

/** A waiting card of the same kind takes the new viewer in; otherwise the oldest waiting card goes when the queue is full. */
function enqueue(type: AlertType, alert: Alert): void {
  const member: Member = { user: alert.user, person: alert.person };
  const group = GROUPED_TYPES.includes(type)
    ? queue.find((waiting) => readsTheSame(waiting, type, alert.platform))
    : undefined;

  if (group) {
    group.members.push(member);
    group.card = cardOfQueued(group);

    return;
  }

  const queued: Queued = {
    type,
    alert,
    members: [member],
    card: { title: '' },
  };

  queued.card = cardOfQueued(queued);
  queue.push(queued);

  if (queue.length > MAX_WAITING) {
    queue.shift();
  }
}

function randomPercent(margin: number): string {
  return `${margin + Math.random() * (100 - 2 * margin)}%`;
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
  const next = queue.shift();

  current.value = next?.card;
  currentPersons = next?.members.map((member) => member.person) ?? [];

  if (!current.value) return;

  const showMs = current.value.imageUrl
    ? settings.stickerDurationMs
    : settings.durationMs;

  spot.value = { left: randomPercent(SIDE_MARGIN), top: randomPercent(TOP_MARGIN) };
  cardKey.value += 1;
  visible.value = false;
  requestAnimationFrame(enter);
  timer = window.setTimeout(leave, Math.max(SHORTEST_SHOW_MS, showMs));
}

/** The title stays on one line: its letters shrink by as much as the line is too wide. */
function fitTitle(): void {
  const title = titleElement.value;

  if (!title) return;

  title.style.fontSize = '';
  title.style.whiteSpace = 'nowrap';

  const share = title.clientWidth / title.scrollWidth;

  if (!(share < 1)) return;

  const themeSize = Number.parseFloat(getComputedStyle(title).fontSize);

  // A hair under the exact share, so rounding never leaves the last letter outside.
  title.style.fontSize = `${themeSize * Math.max(SMALLEST_TITLE_SHARE, share * 0.98)}px`;

  if (share < SMALLEST_TITLE_SHARE) {
    title.style.whiteSpace = 'normal';
  }
}

function onAlert(data: NnzJsonValue, type: string): void {
  if (!isAlertType(type) || !settings.events.includes(type)) return;

  const event = typeof data === 'object' && data !== null && !Array.isArray(data)
    ? data
    : {};

  const alert = alertFrom(type, event);

  if (!isBigEnough(type, alert)) return;

  enqueue(type, alert);

  if (!current.value) {
    showNext();
  }
}

/** Moderation removed a viewer: their waiting cards are dropped and the card on screen leaves at once. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  // A lockdown started: every card goes, whoever it is about.
  if (data?.reason === 'lockdown') {
    queue.splice(0, queue.length);

    if (current.value) {
      window.clearTimeout(timer);
      leave();
    }

    return;
  }

  const author = personKey(data?.authorPlatform ?? '', data?.authorUserId ?? '');

  if (!author) return;

  queue.forEach((waiting) => {
    waiting.members = waiting.members.filter((member) => member.person !== author);

    waiting.card = waiting.members.length > 0
      ? cardOfQueued(waiting)
      : waiting.card;
  });

  queue.splice(0, queue.length, ...queue.filter((waiting) => waiting.members.length > 0));

  if (current.value && currentPersons.includes(author)) {
    window.clearTimeout(timer);
    leave();
  }
}

watch([cardKey, () => settings.anchor], () =>
  nextTick(fitTitle));

onMounted(() => {
  window.addEventListener('resize', fitTitle);
  document.fonts?.addEventListener('loadingdone', fitTitle);
  ALERT_TYPES.forEach((type) => NomNomz.on(type, onAlert));
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  window.clearTimeout(timer);
  window.removeEventListener('resize', fitTitle);
  document.fonts?.removeEventListener('loadingdone', fitTitle);
  ALERT_TYPES.forEach((type) => NomNomz.off(type, onAlert));
  NomNomz.off('retract', onRetract);
});
</script>

<template>
  <div class="nnz-widget nnz-alerts">
    <div
      v-if="current"
      :key="cardKey"
      class="nnz-pill nnz-tilt nnz-placed card"
      :class="{ show: visible }"
      v-bind="placement"
    >
      <span class="nnz-face" />
      <div class="body">
        <img v-if="current.imageUrl" class="sticker" :src="sized(current.imageUrl, 240)" alt="">
        <div ref="titleElement" class="nnz-title">{{ current.title }}</div>
        <div v-if="current.detail" class="nnz-sub">{{ current.detail }}</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.nnz-alerts {
  position: absolute;
  inset: 0;
  pointer-events: none;
}
/* As wide as its one-line title. Without a set width, a card centered from left: 50% only gets the right half of
   the source before the text wraps. */
.card {
  width: max-content;
  min-width: 25.375rem;
  max-width: 70vw;
  opacity: 0;
  translate: 0 -1.631rem;
  scale: 0.96;
  transition: opacity var(--nnz-out) ease-in, translate var(--nnz-in) var(--nnz-ease), scale var(--nnz-in) var(--nnz-ease);
}
/* An anchored card may use the whole source between its edge distances. */
.card[data-anchor] {
  max-width: calc(100vw - var(--nnz-inset-left) - var(--nnz-inset-right));
}
.card.show {
  opacity: 1;
  translate: 0 0;
  scale: 1;
}
.body {
  display: flex;
  flex-direction: column;
  gap: 0.362rem;
  min-width: 0;
}
.sticker {
  display: block;
  max-height: 10.875rem;
  max-width: 100%;
  margin-bottom: 0.544rem;
  border-radius: var(--nnz-radius-inner);
}
</style>
