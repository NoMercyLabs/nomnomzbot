<!--
  Stream recap
  The numbers of the stream as its ending scene: rolling credits, or a grid of cards.

  Have fun making changes to this file and make it your own!

  Try this first: pick the credits layout in the settings. Then find the title-size line in the style part
                  at the bottom and change 4rem to 7.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue';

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
  layout: field.select('credits', {
    credits: 'Credits',
    grid: 'Cards',
  }, {
    label: 'Layout',
    help: 'Credits rolls a list up the screen and loops, like an end screen. Cards shows the recap as a grid of cards.',
    section: 'Appearance',
  }),
  anchor: field.select('top', {
    top: 'Top',
    center: 'Center',
    bottom: 'Bottom',
  }, {
    label: 'Position on screen',
    help: 'Which edge or corner of the browser source this overlay sticks to.',
    section: 'Layout',
  }),
  maxHeight: field.number(0, {
    label: 'Max height (px, 0 = unlimited)',
    help: 'Limits how tall the recap can grow. Anything past it is cut off. 0 keeps the full height.',
    section: 'Appearance',
    min: 0,
    max: 4000,
    step: 1,
  }),
  holdSeconds: field.number(60, {
    label: 'Show time (seconds)',
    section: 'Behavior',
    min: 1,
    max: 600,
    step: 1,
  }),
  rollSeconds: field.number(40, {
    label: 'Roll time (seconds)',
    help: 'How long one pass of the credits takes, from 10 to 300 seconds. A longer time rolls slower.',
    section: 'Behavior',
    min: 10,
    max: 300,
    step: 1,
  }),
  roll: field.toggle(true, {
    label: 'Roll the credits',
    help: 'Turn this off to hold the top of the list still. Viewers who prefer less motion always get a still list.',
    section: 'Behavior',
  }),
  hueByDay: field.toggle(false, {
    label: 'Color by day',
    help: 'When on, the color follows the day of the month, one color for each of 31 days. When off, the recap uses the accent color, or a calm default.',
    section: 'Appearance',
  }),
  timeZone: field.text('', {
    label: 'Time zone',
    help: 'A time zone name such as Europe/Amsterdam or America/New_York. Leave it empty to use the time zone of the viewer.',
    section: 'Content',
  }),
  showSubs: field.toggle(true, {
    label: 'Show subscriptions',
    section: 'Content',
  }),
  showRaids: field.toggle(true, {
    label: 'Show raids',
    section: 'Content',
  }),
  showChatters: field.toggle(true, {
    label: 'Show most active viewers',
    section: 'Content',
  }),
  showSongs: field.toggle(true, {
    label: 'Show song requesters',
    section: 'Content',
  }),
  showBits: field.toggle(true, {
    label: 'Show bits',
    section: 'Content',
  }),
  showFollowers: field.toggle(true, {
    label: 'Show new followers',
    section: 'Content',
  }),
  showRedemptions: field.toggle(true, {
    label: 'Show redemptions',
    section: 'Content',
  }),
  showTopCommands: field.toggle(true, {
    label: 'Show top commands',
    section: 'Content',
  }),
  metrics: field.multiselect(['duration', 'peakViewers', 'followers', 'newFollowers', 'subs', 'gifters', 'selfSubs', 'bits', 'raidsIn', 'redemptions', 'songRequesters', 'chat', 'topChatters', 'commandsRun'], {
    duration: 'Time live',
    peakViewers: 'Peak viewers',
    followers: 'New followers',
    newFollowers: 'New follower names',
    subs: 'Subscription counts',
    gifters: 'Gifters',
    selfSubs: 'Self subscribers',
    bits: 'Bits',
    raidsIn: 'Raids in',
    redemptions: 'Redemptions',
    songRequesters: 'Song requesters',
    chat: 'Chat activity',
    topChatters: 'Most active viewers',
    commandsRun: 'Commands run',
  }, {
    label: 'Stream numbers to read',
    section: 'Content',
  }),
  labels: field.json<Record<string, string>>({
    title: 'Stream recap',
    'kpi.duration': 'Time live',
    'kpi.peak': 'Peak viewers',
    'kpi.messages': 'Chat messages',
    'kpi.commands': 'Commands run',
    'block.subs': 'Subscriptions',
    'block.raids': 'Raids in',
    'block.chatters': 'Top chatters',
    'block.songs': 'Song requests',
    'block.bits': 'Bits',
    'block.followers': 'New followers',
    'block.redemptions': 'Redemptions',
    'block.topCommands': 'Top commands',
    'subs.gifted': 'Gifted',
    'subs.own': 'Subscribed',
    'raids.unit.one': 'raid',
    'raids.unit.other': 'raids',
    'viewers.unit.one': 'viewer',
    'viewers.unit.other': 'viewers',
    'chatters.unit.one': 'chatter',
    'chatters.unit.other': 'chatters',
    'songs.unit.one': 'request',
    'songs.unit.other': 'requests',
    'redemptions.unit': 'redeemed',
    thanks: 'Thanks for watching! You spent {duration} with us.',
    'hours.unit.one': 'hour',
    'hours.unit.other': 'hours',
    hypeTrain: 'Hype train reached level {level}.',
    more: '+{count} more',
  }, {
    label: 'Texts',
    help: 'The words on the screen, as JSON. Keys such as title, kpi.duration and block.subs.',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});
const shared = NomNomz.settings;

const DEFAULT_HOLD_SECONDS = 60;
const ROLL_SECONDS_MIN = 10;
const ROLL_SECONDS_MAX = 300;
/** The accent color the form starts with. It means: use the color of the theme or of the day. */
const START_COLOR = '#ff2d6f';
/** The hue when hueByDay is off. */
const NEUTRAL_HUE = 262;
const REDUCED_MOTION = '(prefers-reduced-motion: reduce)';
const DASH = '—';

/** The word for a label that the saved settings do not have. The same words as in the labels setting. */
const DEFAULT_LABELS: Record<string, string> = {
  title: 'Stream recap',
  'kpi.duration': 'Time live',
  'kpi.peak': 'Peak viewers',
  'kpi.messages': 'Chat messages',
  'kpi.commands': 'Commands run',
  'block.subs': 'Subscriptions',
  'block.raids': 'Raids in',
  'block.chatters': 'Top chatters',
  'block.songs': 'Song requests',
  'block.bits': 'Bits',
  'block.followers': 'New followers',
  'block.redemptions': 'Redemptions',
  'block.topCommands': 'Top commands',
  'subs.gifted': 'Gifted',
  'subs.own': 'Subscribed',
  'raids.unit.one': 'raid',
  'raids.unit.other': 'raids',
  'viewers.unit.one': 'viewer',
  'viewers.unit.other': 'viewers',
  'chatters.unit.one': 'chatter',
  'chatters.unit.other': 'chatters',
  'songs.unit.one': 'request',
  'songs.unit.other': 'requests',
  'redemptions.unit': 'redeemed',
  thanks: 'Thanks for watching! You spent {duration} with us.',
  'hours.unit.one': 'hour',
  'hours.unit.other': 'hours',
  hypeTrain: 'Hype train reached level {level}.',
  more: '+{count} more',
};

type Recap = NnzStreamStatsDto;
type NamedCounts = NnzStreamStatsDto['topChatters'];
type MaybeNumber = number | null | undefined;
/** `roll` moves, `still` stands, `reduced` is a list you scroll by hand. */
type Motion = 'roll' | 'still' | 'reduced';
type Style = Record<string, string>;

interface Row {
  kind: 'row' | 'heading';
  name: string;
  value: string;
  /** 0 shows no number. */
  rank: number;
}

interface Card {
  key: string;
  big: string;
  unit: string;
  rows: Row[];
  note: string;
}

/** A card before the empty ones and the ones that are off go out. */
interface Topic extends Partial<Card> {
  key: string;
  isOn: boolean;
  hasData: boolean;
}

interface Placed {
  card: Card;
  span: number;
  hasWatermark: boolean;
}

const SECONDS_PER_HOUR = 3600;
const SECONDS_PER_MINUTE = 60;
const DAYS_IN_HUE_WHEEL = 31;
const GRID_COLUMNS = 12;
const MAX_CARDS = 12;
const MAX_CARDS_IN_ONE_ROW = 3;
const MAX_CARDS_IN_TWO_ROWS = 8;
const CARDS_IN_TALL_ROW = 2;
const SPARSE_ROWS = 3;
/** The order the sections roll in. */
const SECTION_ORDER = [
  'chatters',
  'subs',
  'followers',
  'raids',
  'redemptions',
  'songs',
  'bits',
  'topCommands',
] as const satisfies readonly string[];

const recap = ref<Recap>();
const isVisible = ref(false);
const hasReducedMotion = ref(false);
const isTall = ref(window.innerHeight > window.innerWidth);
/** How many rows of each card fit. A card that is not measured yet shows all of its rows. */
const shownRows = ref<Record<string, number>>({});
/** The cards whose few rows do not fit at the big size. */
const crowded = ref<string[]>([]);
const root = useTemplateRef('root');
const motionQuery = typeof matchMedia === 'function'
  ? matchMedia(REDUCED_MOTION)
  : undefined;
let hideTimer: number | undefined;
/** Goes up with each show and each lockdown, so a slow older read knows it is too late. */
let showCount = 0;

/** An empty or unknown time zone is the time zone of the computer. */
const zone = computed(() => {
  try {
    const format = new Intl.DateTimeFormat('en-US', { timeZone: settings.timeZone });

    return format.resolvedOptions().timeZone;
  } catch {
    return undefined;
  }
});

const dateText = computed(() => {
  const start = recap.value?.stream?.startedAt;

  if (!start)
    return '';

  const format = new Intl.DateTimeFormat('en-US', { timeZone: zone.value, dateStyle: 'medium' });

  return format.format(new Date(start));
});

/** One fixed hue, or with hueByDay one hue for each day of the month. */
const baseHue = computed(() => {
  if (!settings.hueByDay)
    return NEUTRAL_HUE;

  const date = dateOf(recap.value?.stream?.startedAt);

  if (!date)
    return 0;

  const format = new Intl.DateTimeFormat('en-GB', { timeZone: zone.value, day: 'numeric' });
  const day = Number(format.format(date));

  return ((day - 1) * 360) / DAYS_IN_HUE_WHEEL;
});

const avatarUrl = computed(() => recap.value?.channel?.avatarUrl ?? '');
const channelName = computed(() => recap.value?.channel?.name ?? '');

const thanks = computed(() => {
  const seconds = recap.value?.duration;

  if (!isNumber(seconds))
    return '';

  const hours = Math.max(1, Math.round(seconds / SECONDS_PER_HOUR));
  const unit = counted('hours.unit', hours);

  return label('thanks').replace('{duration}', `${hours} ${unit}`);
});

const cards = computed(() =>
  recap.value
    ? cardsOf(recap.value)
    : []);

const sections = computed(() => SECTION_ORDER.flatMap((key) => {
  const card = cards.value.find((one) => one.key === key);

  return card?.rows.length
    ? [{
        key,
        heading: label(`block.${key}`),
        rows: card.rows,
      }]
    : [];
}));

const hype = computed(() =>
  recap.value && settings.showSubs
    ? hypeLine(recap.value)
    : '');

const liveText = computed(() => {
  const time = formatDuration(recap.value?.duration);

  return `${label('kpi.duration')} ${time}`;
});

/** The recap page of the dashboard sets `fit` for its picture: a still cannot roll, so it shows the cards. */
const layout = computed(() =>
  shared.fit === true
    ? 'grid'
    : settings.layout);

const motion = computed<Motion>(() => {
  if (hasReducedMotion.value)
    return 'reduced';

  return settings.roll
    ? 'roll'
    : 'still';
});

const rootStyle = computed(() => {
  const style: Style = { '--base': `${baseHue.value}deg` };

  if (settings.accentColor && settings.accentColor !== START_COLOR) {
    style['--nnz-accent'] = settings.accentColor;
  }

  if (settings.maxHeight > 0) {
    style['max-height'] = `${settings.maxHeight}px`;
    style.overflow = 'hidden';
  }

  return style;
});

/** The loop is the same column twice, and the roll moves up by one column. */
const copies = computed(() =>
  motion.value === 'roll'
    ? [0, 1]
    : [0]);

const rollStyle = computed(() => {
  const atLeast = Math.max(ROLL_SECONDS_MIN, settings.rollSeconds);
  const seconds = Math.min(ROLL_SECONDS_MAX, atLeast);
  const style: Style = {};

  if (motion.value === 'roll') {
    style['--roll-seconds'] = `${seconds}s`;
  }

  return style;
});

const timeRange = computed(() => {
  const from = clock(recap.value?.stream?.startedAt, false);
  const to = clock(recap.value?.stream?.endedAt, true);

  return from && to
    ? `${from} to ${to}`
    : '';
});

const subtitle = computed(() => {
  const parts = [channelName.value, recap.value?.stream?.game, dateText.value];

  return parts.filter(Boolean).join(' · ');
});

const kpis = computed(() => [
  {
    key: 'duration',
    value: formatDuration(recap.value?.duration),
    note: timeRange.value,
  },
  {
    key: 'peak',
    value: stat(recap.value?.peakViewers),
    note: '',
  },
  {
    key: 'messages',
    value: stat(recap.value?.chat?.messages),
    note: '',
  },
  {
    key: 'commands',
    value: stat(recap.value?.commandsRun?.total),
    note: '',
  },
]);

/** The avatar is a faint watermark in the first card of the last row. */
const placed = computed<Placed[]>(() => {
  const list = cards.value.slice(0, MAX_CARDS);
  const sizes = rowSizes(list.length);
  const spans = sizes.flatMap((size) => Array.from({ length: size }, () =>
    GRID_COLUMNS / size));
  const lastRowStart = list.length - (sizes.at(-1) ?? 0);

  return list.map((card, index) => ({
    card,
    span: spans[index] ?? GRID_COLUMNS,
    hasWatermark: index === lastRowStart,
  }));
});

const gridStyle = computed(() => {
  const rows = rowSizes(placed.value.length).length;

  return { gridTemplateRows: `repeat(${rows}, minmax(0, 1fr))` };
});

function sized(url: string, width: number): string {
  return NomNomz.image(url, width);
}

function isNumber(value: MaybeNumber): value is number {
  return Number.isFinite(value);
}

function label(key: string): string {
  return settings.labels[key] || DEFAULT_LABELS[key] || '';
}

/** The word for one (`key.one`) or for any other number (`key.other`). */
function counted(key: string, count: MaybeNumber): string {
  return count === 1
    ? label(`${key}.one`)
    : label(`${key}.other`);
}

function stat(value: MaybeNumber): string {
  return isNumber(value)
    ? value.toLocaleString('en-US')
    : DASH;
}

function formatDuration(seconds: MaybeNumber): string {
  if (!isNumber(seconds))
    return DASH;

  const hours = Math.floor(seconds / SECONDS_PER_HOUR);
  const minutes = Math.floor((seconds % SECONDS_PER_HOUR) / SECONDS_PER_MINUTE);
  const padded = String(minutes).padStart(2, '0');

  return `${hours}h ${padded}m`;
}

function dateOf(text: string | null | undefined): Date | undefined {
  const date = new Date(text ?? '');

  return Number.isNaN(date.getTime())
    ? undefined
    : date;
}

function clock(text: string | null | undefined, withZone: boolean): string {
  const date = dateOf(text);

  if (!date)
    return '';

  const format = new Intl.DateTimeFormat('en-GB', {
    timeZone: zone.value,
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
    timeZoneName: withZone
      ? 'short'
      : undefined,
  });

  return format.format(date);
}

function row(name: string, value = '', rank = 0): Row {
  return {
    kind: 'row',
    name,
    value,
    rank,
  };
}

function countRows(items: NamedCounts): Row[] {
  return (items ?? []).map((item) => row(item.name, stat(item.count)));
}

function rankedRows(items: NamedCounts): Row[] {
  return countRows(items).map((one, index) => ({ ...one, rank: index + 1 }));
}

function nameRows(names: string[] | null | undefined): Row[] {
  return (names ?? []).map((name) => row(name));
}

function withHeading(key: string, rows: Row[]): Row[] {
  const name = label(key);

  return rows.length && name
    ? [{
        kind: 'heading',
        name,
        value: '',
        rank: 0,
      }, ...rows]
    : rows;
}

function subsRows(data: Recap): Row[] {
  const gifted = withHeading('subs.gifted', countRows(data.gifters));
  const own = withHeading('subs.own', nameRows(data.selfSubs));

  return [gifted, own].flat();
}

/** Empty, so hidden, when no hype train ended during the stream. */
function hypeLine(data: Recap): string {
  return data.hypeTrain
    ? label('hypeTrain').replace('{level}', String(data.hypeTrain.level))
    : '';
}

function raidsUnit(raids: number, viewers: number): string {
  const raidWord = counted('raids.unit', raids);
  const viewerWord = counted('viewers.unit', viewers);

  return `${raidWord} · ${stat(viewers)} ${viewerWord}`;
}

function topicsOf(data: Recap): Topic[] {
  const raids = data.raidsIn ?? [];
  const raiders = raids.reduce((sum, raid) => sum + (raid.viewers || 0), 0);
  const { subs, chat, songRequesters: songs, bits, redemptions, commandsRun } = data;

  return [
    {
      key: 'subs',
      big: stat(subs?.total),
      rows: subsRows(data),
      note: hypeLine(data),
      isOn: settings.showSubs,
      hasData: Boolean(subs?.total || data.gifters?.length || data.selfSubs?.length),
    },
    {
      key: 'raids',
      big: stat(raids.length),
      unit: raidsUnit(raids.length, raiders),
      rows: raids.map((raid) => row(raid.name, stat(raid.viewers))),
      isOn: settings.showRaids,
      hasData: raids.length > 0,
    },
    {
      key: 'chatters',
      big: chat
        ? stat(chat.uniqueChatters)
        : '',
      unit: chat
        ? counted('chatters.unit', chat.uniqueChatters)
        : '',
      rows: rankedRows(data.topChatters),
      isOn: settings.showChatters,
      hasData: Boolean(data.topChatters?.length || chat?.uniqueChatters),
    },
    {
      key: 'songs',
      big: stat(songs?.total),
      unit: counted('songs.unit', songs?.total),
      rows: rankedRows(songs?.top),
      isOn: settings.showSongs,
      hasData: Boolean(songs?.total || songs?.top?.length),
    },
    {
      key: 'bits',
      big: stat(bits?.total),
      rows: countRows(bits?.top),
      isOn: settings.showBits,
      hasData: Boolean(bits?.total),
    },
    {
      key: 'followers',
      big: stat(data.followers),
      rows: nameRows(data.newFollowers),
      isOn: settings.showFollowers,
      hasData: Boolean(data.followers),
    },
    {
      key: 'redemptions',
      big: stat(redemptions?.total),
      unit: label('redemptions.unit'),
      rows: countRows(redemptions?.top),
      isOn: settings.showRedemptions,
      hasData: Boolean(redemptions?.total),
    },
    {
      key: 'topCommands',
      rows: rankedRows(commandsRun?.top),
      isOn: settings.showTopCommands,
      hasData: Boolean(commandsRun?.top?.length),
    },
  ];
}

function cardsOf(data: Recap): Card[] {
  const topics = topicsOf(data).filter((topic) => topic.isOn && topic.hasData);

  return topics.map(({ key, big = '', unit = '', rows = [], note = '' }) =>
    ({
      key,
      big,
      unit,
      rows,
      note,
    }));
}

/**
 * How many cards each row of the grid holds: 5 cards are 3 over 2, 7 are 4 over 3, 9 are 3 over 3 over 3.
 * A page taller than wide holds two in a row, or names would not fit.
 */
function rowSizes(count: number): number[] {
  if (!count)
    return [];

  if (isTall.value) {
    const rows = Math.ceil(count / CARDS_IN_TALL_ROW);

    return [...Array(rows).keys()].map((index) =>
      Math.min(CARDS_IN_TALL_ROW, count - index * CARDS_IN_TALL_ROW));
  }

  if (count <= MAX_CARDS_IN_ONE_ROW)
    return [count];

  const rows = count <= MAX_CARDS_IN_TWO_ROWS
    ? 2
    : 3;

  return [0, 1, 2].slice(0, rows).map((index) => Math.ceil((count - index) / rows));
}

function visibleRows(card: Card): Row[] {
  return card.rows.slice(0, shownRows.value[card.key]);
}

/** Says how many rows of a card did not fit. Empty when all of them show. */
function moreText(card: Card): string {
  const hidden = card.rows.slice(visibleRows(card).length);
  const count = hidden.filter((row) => row.kind === 'row').length;

  return count > 0
    ? label('more').replace('{count}', String(count))
    : '';
}

/** Counts the rows that fit whole in a card. A heading left at the end goes too. */
function countWholeRows(box: HTMLElement): number {
  const edge = box.getBoundingClientRect().bottom;
  const items = [...box.querySelectorAll<HTMLElement>('.list > *')];
  const whole = items.filter((item) => item.getBoundingClientRect().bottom <= edge + 0.5);
  let count = whole.length;

  while (items[count - 1]?.classList.contains('sect')) {
    count -= 1;
  }

  return count;
}

function measureCards(): void {
  const boxes = root.value?.querySelectorAll<HTMLElement>('[data-block] .scroll') ?? [];
  const next: Record<string, number> = {};

  for (const box of boxes) {
    const card = box.closest<HTMLElement>('[data-block]');

    next[card?.dataset.block ?? ''] = countWholeRows(box);
  }

  shownRows.value = next;
}

/** A card with few rows draws them big, unless that size would hide some of them. */
function isSparse(card: Card): boolean {
  return card.rows.length <= SPARSE_ROWS && !crowded.value.includes(card.key);
}

/** Every row has to be drawn before the ones that fit can be counted. */
async function drawAndMeasure(): Promise<void> {
  shownRows.value = {};
  await nextTick();
  measureCards();
}

async function measureAll(): Promise<void> {
  crowded.value = [];
  await drawAndMeasure();

  crowded.value = placed.value
    .map(({ card }) => card)
    .filter((card) => isSparse(card) && visibleRows(card).length < card.rows.length)
    .map((card) => card.key);

  if (crowded.value.length) {
    await drawAndMeasure();
  }
}

/** The theme font loads after the first draw and has other sizes, so the rows are counted again with it. */
async function refit(): Promise<void> {
  isTall.value = window.innerHeight > window.innerWidth;
  await measureAll();
  await document.fonts?.ready;
  await measureAll();
}

/** No metric picked reads them all. When the read fails, the recap shows what the event brought. */
async function read(data: Recap): Promise<Recap> {
  const metrics: NnzStreamMetricKey[] = settings.metrics.length
    ? [...settings.metrics, 'channel', 'hypeTrain']
    : [];

  try {
    return await NomNomz.data.streamStats({ stream: data.stream?.id || undefined, metrics });
  } catch {
    return data;
  }
}

function hide(): void {
  isVisible.value = false;
}

async function onShow(data: Recap): Promise<void> {
  if (!data) return;

  showCount += 1;

  const showNumber = showCount;
  const loaded = await read(data);

  if (showNumber !== showCount) return;

  recap.value = loaded;
  isVisible.value = true;
  window.clearTimeout(hideTimer);

  const seconds = settings.holdSeconds > 0
    ? Math.max(1, settings.holdSeconds)
    : DEFAULT_HOLD_SECONDS;

  hideTimer = window.setTimeout(hide, seconds * 1000);
}

/** A lockdown started: the recap leaves, also one that is still being read. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  showCount += 1;
  window.clearTimeout(hideTimer);
  hide();
}

function syncMotion(): void {
  hasReducedMotion.value = motionQuery?.matches ?? false;
}

watch(recap, refit);

onMounted(() => {
  syncMotion();
  motionQuery?.addEventListener('change', syncMotion);
  window.addEventListener('resize', refit);
  NomNomz.on('raid_recap.show', onShow);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  window.clearTimeout(hideTimer);
  motionQuery?.removeEventListener('change', syncMotion);
  window.removeEventListener('resize', refit);
  NomNomz.off('raid_recap.show', onShow);
  NomNomz.off('retract', onRetract);
});
</script>

<template>
  <!-- The look comes from /overlay/theme.css (.nnz-* parts, --nnz-* tokens); hueByDay only changes the accent. -->
  <div v-if="recap"
       ref="root"
       class="nnz-widget nnz-plain nnz-band recap"
       :data-anchor="settings.anchor"
       :data-visible="isVisible"
       :data-layout="layout"
       :data-motion="motion"
       :data-hue="settings.hueByDay ? 'day' : undefined"
       :style="rootStyle"
  >
    <div v-if="layout === 'credits'" class="credits">
      <header class="nnz-card top">
        <img v-if="avatarUrl"
             class="nnz-avatar avatar"
             :src="sized(avatarUrl, 128)"
             crossorigin="anonymous"
             alt=""
        />
        <div class="who">
          <h1 class="nnz-title title">{{ label('title') }}</h1>
          <div v-if="channelName" class="channel">{{ channelName }}</div>
          <div class="meta">
            <span class="date">{{ dateText }}</span>
            <span class="nnz-accent-text live">{{ liveText }}</span>
          </div>
        </div>
      </header>

      <div class="stage">
        <div class="roll" :style="rollStyle">
          <div v-for="copy in copies" :key="copy" class="track" :aria-hidden="copy > 0 ? 'true' : undefined">
            <section v-for="section in sections" :key="section.key" class="credit" :data-section="section.key">
              <h2 class="nnz-chip">{{ section.heading }}</h2>
              <template v-for="(entry, index) in section.rows" :key="index">
                <h3 v-if="entry.kind === 'heading'" class="group">{{ entry.name }}</h3>
                <div v-else class="nnz-row entry">
                  <span class="n">{{ entry.name }}</span>
                  <span v-if="entry.value" class="v">{{ entry.value }}</span>
                </div>
              </template>
            </section>
            <p v-if="hype" class="hype">{{ hype }}</p>
            <p v-if="thanks" class="thanks">{{ thanks }}</p>
          </div>
        </div>
      </div>
    </div>

    <div v-else class="wrap" :class="{ tall: isTall }">
      <header>
        <div class="nnz-card brand">
          <svg class="logo"
               viewBox="0 0 130 130"
               fill="none"
               xmlns="http://www.w3.org/2000/svg"
               aria-hidden="true"
          >
            <path fill-rule="evenodd" clip-rule="evenodd" d="M49.9746 104.882C45.1151 108.166 42.6854 109.807 40.6684 109.696C38.9115 109.598 37.2859 108.735 36.2217 107.334C35 105.725 35 102.792 35 96.9276V33.0725C35 27.2077 35 24.2753 36.2217 22.6666C37.2859 21.2653 38.9115 20.4018 40.6684 20.3045C42.6854 20.1929 45.1151 21.8346 49.9747 25.1181L97.2274 57.0456C101.17 59.7098 103.142 61.0419 103.831 62.7154C104.434 64.1789 104.434 65.8212 103.831 67.2847C103.142 68.9583 101.17 70.2904 97.2274 72.9545L49.9746 104.882ZM126 21.0001C128.209 21.0001 130 22.7909 130 25.0001V105C130 107.209 128.209 109 126 109H116.5C114.291 109 112.5 107.209 112.5 105V25.0001C112.5 22.7909 114.291 21.0001 116.5 21.0001H126Z" style="fill: var(--nnz-accent)" />
            <path fill-rule="evenodd" clip-rule="evenodd" d="M9.35914 108.676C5.3744 111.369 0 108.514 0 103.705V26.2953C0 21.4863 5.37442 18.6314 9.35916 21.3238L66.6421 60.0285C70.1633 62.4077 70.1633 67.5925 66.6421 69.9716L9.35914 108.676ZM91 21.0001C93.2091 21.0001 95 22.7909 95 25.0001V105C95 107.209 93.2091 109 91 109H81.5C79.2909 109 77.5 107.209 77.5 105V25.0001C77.5 22.7909 79.2909 21.0001 81.5 21.0001H91Z" style="fill: var(--nnz-text)" />
          </svg>
          <div>
            <h1 class="nnz-title">{{ label('title') }}</h1>
            <div class="nnz-sub sub">{{ subtitle }}</div>
          </div>
        </div>
        <div v-if="thanks" class="thanks">{{ thanks }}</div>
      </header>

      <section class="kpis">
        <div v-for="kpi in kpis"
             :key="kpi.key"
             class="nnz-card card kpi"
             :class="{ lead: kpi.key === 'duration' }"
             :data-block="kpi.key"
        >
          <div class="nnz-chip label">{{ label(`kpi.${kpi.key}`) }}</div>
          <div class="nnz-title num">{{ kpi.value }}</div>
          <div v-if="kpi.note" class="note">{{ kpi.note }}</div>
        </div>
      </section>

      <section class="grid" :style="gridStyle">
        <div v-for="{ card, span, hasWatermark } in placed"
             :key="card.key"
             class="nnz-card card block"
             :class="{ sparse: isSparse(card), bare: card.rows.length === 0 }"
             :data-block="card.key"
             :style="{ gridColumn: `span ${span}` }"
        >
          <img v-if="hasWatermark && avatarUrl"
               class="watermark"
               :src="sized(avatarUrl, 256)"
               crossorigin="anonymous"
               alt=""
          />
          <div class="nnz-chip label">{{ label(`block.${card.key}`) }}</div>
          <div v-if="card.big" class="nnz-title big">{{ card.big }}<small v-if="card.unit">{{ card.unit }}</small></div>
          <div v-if="card.rows.length" class="scroll" :class="{ fit: card.note }">
            <div class="list">
              <template v-for="(entry, index) in visibleRows(card)" :key="index">
                <div v-if="entry.kind === 'heading'" class="sect">{{ entry.name }}</div>
                <div v-else class="nnz-row row">
                  <span v-if="entry.rank" class="nnz-num r">{{ entry.rank }}</span>
                  <span class="n">{{ entry.name }}</span>
                  <span class="v">{{ entry.value }}</span>
                </div>
              </template>
            </div>
          </div>
          <div v-if="card.note" class="hype">{{ card.note }}</div>
          <div v-if="moreText(card)" class="more">{{ moreText(card) }}</div>
        </div>
      </section>
    </div>
  </div>
</template>

<style scoped>
/* Shared: the full-screen theme surface, the accent (hueByDay swaps only the accent) and the fade in. */
.recap {
  --base: 0deg;
  position: fixed;
  inset: 0;
  color: var(--nnz-text);
  background: color-mix(in srgb, var(--nnz-surface) 90%, var(--nnz-accent));
  opacity: 0;
  transition: opacity 0.8s ease;
}
/* Print: the chosen color IS the surface and its ink is picked against it, so a tint would break that contrast. */
[data-nnz-theme='print'] .recap { background: var(--nnz-surface); }
.recap[data-hue='day'] { --nnz-accent: hsl(var(--base) 100% 45%); } /* theme-exempt: the accent computed from the stream date (hueByDay) */
[data-nnz-theme='ink'] .recap[data-hue='day'] { --nnz-accent: hsl(var(--base) 100% 62%); } /* theme-exempt: the stream-date accent, lighter on the black surface */
/* The theme tokens that read the accent are set again here, so a day hue or the streamer's accentColor reaches them. */
:root:not([data-nnz-theme]) .recap,
[data-nnz-theme='sticker'] .recap { --nnz-shadow: 0.375rem 0.375rem 0 var(--nnz-accent), 0.375rem 0.375rem 0 0.25rem var(--nnz-line); --nnz-num-text: var(--nnz-accent-text); }
[data-nnz-theme='ink'] .recap { --nnz-num-bg: var(--nnz-accent); }
.recap[data-visible='true'] { opacity: 1; }
.hype { font-weight: 500; color: var(--nnz-muted); }

/* Credits layout: the look knobs are the variables below; the type sizes follow the 1920 x 1080 scene in rem. */
.recap[data-layout='credits'] {
  --page-pad: 4rem;
  --column: 56.25rem;
  --gap: 3.5rem;
  --fade: 7.5rem;
  --avatar: 8rem;
  --title-size: 4rem;
  --name-size: 2.375rem;
  --heading-size: 1.375rem;
}
.credits { position: absolute; inset: var(--page-pad); display: grid; grid-template-rows: auto minmax(0, 1fr); gap: 2rem; }
.top { justify-content: flex-start; align-items: center; gap: 2rem; padding: var(--nnz-pad) 2rem var(--nnz-pad) var(--nnz-pad); justify-self: start; }
.avatar { width: var(--avatar); height: var(--avatar); }
.title { font-size: var(--title-size); }
.channel { margin-top: 0.625rem; font-size: 1.875rem; font-weight: 700; }
.meta { margin-top: 0.5rem; display: flex; gap: 1.5rem; font-size: 1.5rem; font-weight: 600; color: var(--nnz-muted); }
.meta .live { font-weight: 800; }
.stage { position: relative; overflow: hidden; container-type: size; mask-image: linear-gradient(to bottom, transparent 0, #000 var(--fade), #000 calc(100% - var(--fade)), transparent 100%); } /* theme-exempt: a fade mask, not a visible color */
.roll { display: flex; flex-direction: column; align-items: center; }
.track { width: min(100%, var(--column)); min-height: 100cqh; padding-bottom: var(--gap); display: flex; flex-direction: column; align-items: stretch; }
.credit { text-align: center; margin-bottom: var(--gap); }
.credit h2 { margin: 0 0 1.25rem; padding: 0.5rem 1rem; font-size: var(--heading-size); letter-spacing: 0.188rem; text-transform: uppercase; }
.group { margin: 1.25rem 0 0.5rem; font-size: 1.125rem; font-weight: 800; letter-spacing: 0.125rem; text-transform: uppercase; color: var(--nnz-muted); }
.entry { justify-content: center; align-items: baseline; gap: 1rem; padding: 0.125rem 1.25rem; font-size: var(--name-size); font-weight: 700; line-height: 1.5; }
.entry .n { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.entry .v { font-weight: 600; font-variant-numeric: tabular-nums; color: var(--nnz-muted); }
.credits .hype { text-align: center; font-size: 1.625rem; margin: 0 0 var(--gap); }
.credits .thanks { text-align: center; font-size: 2.125rem; font-weight: 700; margin: 0; }
.recap[data-motion='roll'] .roll { animation: roll var(--roll-seconds) linear infinite; will-change: transform; }
.recap[data-motion='still'] .stage { mask-image: linear-gradient(to bottom, #000 calc(100% - var(--fade)), transparent 100%); } /* theme-exempt: a fade mask, not a visible color */
.recap[data-motion='reduced'] .stage { overflow-y: auto; mask-image: none; scrollbar-width: none; }
.stage::-webkit-scrollbar { display: none; }
@keyframes roll { from { transform: translateY(0); } to { transform: translateY(-50%); } }

/* Grid layout (Stoney's own look): theme cards in a 12-column grid. */
.wrap { position: absolute; inset: 3rem 4rem; display: grid; grid-template-columns: minmax(0, 1fr); grid-template-rows: auto auto 1fr; gap: 1.75rem; }
header { display: flex; align-items: flex-end; justify-content: space-between; }
.brand { display: flex; align-items: center; gap: 1.5rem; padding: var(--nnz-pad) 1.75rem var(--nnz-pad) var(--nnz-pad); }
.logo { width: 6.875rem; height: 6.875rem; flex: none; transform: skewX(-1deg); }
h1 { font-size: 4rem; letter-spacing: -0.063rem; line-height: 1; margin: 0; }
.sub { margin-top: 0.625rem; font-size: 1.625rem; }
/* The padding of both card groups is the room of the theme's hard shadow, so their edges line up. */
.kpis { display: grid; grid-template-columns: repeat(4, 1fr); gap: 1.5rem; padding-right: 0.625rem; }
.tall header { flex-direction: column; align-items: flex-start; gap: 1.75rem; }
.tall .kpis { grid-template-columns: repeat(2, 1fr); }
.grid { display: grid; grid-template-columns: repeat(12, minmax(0, 1fr)); gap: 1.5rem; min-height: 0; padding: 0 0.625rem 0.625rem 0; }
.block { position: relative; }
.block > :not(.watermark, .more) { position: relative; }
/* Beside the card's label, out of the flow: it shows after the rows are counted and must not take a row's room. */
.more { position: absolute; top: var(--nnz-pad); right: var(--nnz-pad); padding: 0.375rem 0; font-size: 1.063rem; font-weight: 700; color: var(--nnz-muted); }
.watermark { position: absolute; left: -8%; bottom: -12%; height: 90%; aspect-ratio: 1; border-radius: 50%; object-fit: cover; filter: grayscale(1); opacity: 0.12; pointer-events: none; }
.card {
  display: flex;
  flex-direction: column;
  min-height: 0;
}
.label { align-self: flex-start; font-size: 1.063rem; letter-spacing: 0.087rem; text-transform: uppercase; margin-bottom: 0.5rem; }
.kpi .num { font-size: 3.75rem; line-height: 1; font-variant-numeric: tabular-nums; }
.kpi.lead .num { font-size: 4.75rem; color: var(--nnz-accent-text); }
.kpi .note { margin-top: 0.5rem; font-size: 1.125rem; color: var(--nnz-muted); font-weight: 600; }
.big { font-size: 2.75rem; line-height: 1; margin-bottom: 0.5rem; font-variant-numeric: tabular-nums; }
.big small { font-size: 1.25rem; font-weight: 600; letter-spacing: normal; color: var(--nnz-muted); margin-left: 0.5rem; }
.list { display: grid; gap: 0.375rem; padding-bottom: 0.375rem; }
.list .nnz-row + .nnz-row { margin-top: 0; }
.row { --nnz-row-pad: 0.375rem; font-size: 1.25rem; font-weight: 700; padding: var(--nnz-row-pad) 0.75rem var(--nnz-row-pad) var(--nnz-row-pad); }
.row .n { flex: 1; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; line-height: 1.35; }
.row .v { font-weight: 800; font-variant-numeric: tabular-nums; }
.row .r { min-width: 1.75rem; height: 1.75rem; font-size: 0.938rem; }
.sect { font-size: 0.938rem; font-weight: 800; letter-spacing: 0.087rem; text-transform: uppercase; color: var(--nnz-muted); margin: 0.875rem 0 0.5rem; }
.scroll { flex: 1; min-height: 0; overflow: hidden; }
.scroll.fit { flex: 0 1 auto; }
.wrap .hype { margin-top: 0.75rem; font-size: 1.188rem; }
.wrap .thanks { max-width: 47.5rem; text-align: right; font-size: 1.625rem; font-weight: 600; color: inherit; }
/* A card with three rows or fewer would sit mostly empty at the list size, so its rows grow. The count keeps the size of the other cards. */
.sparse .row { --nnz-row-pad: 0.625rem; font-size: 1.75rem; }
.sparse .sect { font-size: 1.063rem; }
/* Sticker rows have no background of their own, so they line up with the label and the count above them. */
:root:not([data-nnz-theme]) .list .row,
[data-nnz-theme='sticker'] .list .row { padding-inline: 0; }
.bare .big { font-size: 7rem; margin-bottom: 0; }
</style>
