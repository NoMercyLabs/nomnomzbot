<!--
  Event ticker
  The latest follows, subs, cheers, raids and tips as chips that scroll by in an endless row.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .chip and change font-size from 1.359rem to 2.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import {
  computed,
  onMounted,
  onUnmounted,
  shallowRef,
  useTemplateRef,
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
  anchor: field.select('center', {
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
  maxHeight: field.number(0, {
    label: 'Max height (px, 0 = unlimited)',
    help: 'Limits how tall the list can grow. Anything past it is cut off. 0 keeps the full height.',
    section: 'Layout',
    min: 0,
    max: 4000,
    step: 1,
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
    label: 'Event types',
    section: 'Content',
  }),
  speed: field.number(60, {
    label: 'Scroll speed',
    section: 'Behavior',
    min: 0,
  }),
  count: field.number(20, {
    label: 'Items kept',
    section: 'Behavior',
    min: 1,
    max: 50,
    step: 1,
  }),
  fullWidth: field.toggle(true, {
    label: 'Full width',
    help: 'The bar spans the whole browser source. Turn it off to set your own width.',
    section: 'Layout',
  }),
  width: field.number(800, {
    label: 'Width (px)',
    help: 'The bar width when full width is off. It never gets wider than the browser source.',
    section: 'Layout',
    min: 100,
    max: 3840,
    step: 1,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

interface Payload {
  [key: string]: NnzJsonValue;
}

interface Chip {
  icon: string;
  text: string;
}

/** One chip on the belt. Its place lives outside Vue, so a frame never draws the list again. */
interface Slot {
  key: number;
  chip: Chip;
  /** When the event happened, in milliseconds since 1970. */
  cameInAt: number;
  x: number;
  width: number;
  /** Rides across one time and does not come back: a test, or a chip that is too old. */
  once: boolean;
  /** New, and not on screen yet. */
  fresh: boolean;
  element?: HTMLElement;
}

/** The least room between two chips, in pixels. */
const GAP = 18;
const LONGEST_FRAME_MS = 100;
/** A raid comes in before its lockdown starts. The bot leaves out the same minute after a reload. */
const RAID_LEAD_MS = 60_000;
const DEFAULT_SPEED = 60;

/** The distance to each side: its own margin, else the distance of the whole overlay. */
const MARGIN = {
  top: 'var(--nnz-m-top, var(--nnz-edge))',
  right: 'var(--nnz-m-right, var(--nnz-edge))',
  bottom: 'var(--nnz-m-bottom, var(--nnz-edge))',
  left: 'var(--nnz-m-left, var(--nnz-edge))',
} as const;

const CHIPS: Readonly<Record<string, ((user: string, event: Payload) => Chip) | undefined>> = {
  follow: (user) => ({ icon: '★', text: `${user} followed` }),
  subscription: (user) => ({ icon: '✦', text: `${user} subscribed` }),
  resub: (user, event) => ({ icon: '✦', text: `${user} resubbed ${event.months || 0}mo` }),
  gift: (user, event) => ({ icon: '✚', text: `${user} gifted ${event.count || 1}` }),
  cheer: (user, event) => ({ icon: '◆', text: `${user} cheered ${event.bits || 0}` }),
  raid: (user, event) => ({ icon: '⚑', text: `${user} raided ${event.viewerCount || 0}` }),
  'supporter.tip': (user, event) => ({ icon: '♥', text: `${user} tipped ${money(event)}` }),
  'supporter.membership': (user, event) => ({
    icon: '♥',
    text: event.quantity
      ? `${user} became a member (${event.quantity}mo)`
      : `${user} became a member`,
  }),
  'supporter.merch': (user, event) => ({
    icon: '♥',
    text: event.quantity
      ? `${user} bought merch x${event.quantity}`
      : `${user} bought merch`,
  }),
  'supporter.charity': (user, event) => ({
    icon: '♥',
    text: `${user} donated ${money(event)} to charity`,
  }),
  voice_trigger: (_user, event) => ({
    icon: '♪',
    text: `${event.word} (${event.count})`,
  }),
};

/** The events a platform has its own words for. Every other event reads as in CHIPS. */
const PLATFORM_CHIPS: Readonly<Record<
  string,
  Readonly<Record<string, ((user: string, event: Payload) => Chip) | undefined>> | undefined
>> = {
  youtube: {
    subscription: (user) => ({ icon: '✦', text: `${user} became a member` }),
    resub: (user, event) => ({
      icon: '✦',
      text: `${user} has been a member for ${event.months || 0}mo`,
    }),
    gift: (user, event) => ({
      icon: '✚',
      text: event.count === 1
        ? `${user} gifted 1 membership`
        : `${user} gifted ${event.count || 1} memberships`,
    }),
    cheer: (user, event) => ({ icon: '◆', text: `${user} sent a ${superChat(event)}` }),
  },
  kick: {
    cheer: (user, event) => ({
      icon: '◆',
      text: event.bits === 1
        ? `${user} sent 1 Kick`
        : `${user} sent ${event.bits || 0} Kicks`,
    }),
  },
};

const EVENT_TYPES = Object.keys(CHIPS);

const band = useTemplateRef('band');
const slots = shallowRef<Slot[]>([]);
/** The same chips from left to right. */
let belt: Slot[] = [];
let bandWidth = 0;
/** The room between two chips now. A short row spreads out, so it fills the band. */
let spacing = GAP;
let lastKey = 0;
let lastFrame = 0;
let frameRequest = 0;
const resize = new ResizeObserver(measureBand);

const anchor = computed(() => settings.anchor);

const maxHeightStyle = computed(() =>
  settings.maxHeight > 0
    ? { maxHeight: `${settings.maxHeight}px` }
    : {});

const verticalStyle = computed(() => {
  if (anchor.value.startsWith('top'))
    return {
      top: MARGIN.top,
      bottom: 'auto',
      '--ty': '0',
    };

  return anchor.value.startsWith('bottom')
    ? {
        top: 'auto',
        bottom: MARGIN.bottom,
        '--ty': '0',
      }
    : {
        top: '50%',
        bottom: 'auto',
        '--ty': `calc(-50% + (${MARGIN.top} - ${MARGIN.bottom}) / 2)`,
      };
});

/** A band with its own width sits left, right or in the middle, and never passes the side margins. */
const horizontalStyle = computed(() => {
  if (settings.fullWidth)
    return {
      left: '0',
      right: '0',
      '--tx': '0',
    };

  const width = `min(calc(${settings.width} * var(--nnz-px)), calc(100% - ${MARGIN.left} - ${MARGIN.right}))`;

  if (anchor.value.endsWith('left'))
    return {
      width,
      left: MARGIN.left,
      '--tx': '0',
    };

  return anchor.value.endsWith('right')
    ? {
        width,
        right: MARGIN.right,
        '--tx': '0',
      }
    : {
        width,
        left: '50%',
        '--tx': `calc(-50% + (${MARGIN.left} - ${MARGIN.right}) / 2)`,
      };
});

/** The amount of a tip comes in cents. */
function money(event: Payload): string {
  const amount = (Number(event.amountMinor) || 0) / 100;

  return `${amount.toFixed(2)} ${event.currency || ''}`.trim();
}

/** Only a sticker has a picture. The price is what YouTube shows, with its own currency. */
function superChat(event: Payload): string {
  const name = event.imageUrl
    ? 'Super Sticker'
    : 'Super Chat';

  return event.amountDisplay
    ? `${name} of ${event.amountDisplay}`
    : name;
}

function chipFor(type: string, event: Payload): Chip | undefined {
  const words = PLATFORM_CHIPS[String(event.provider)]?.[type] ?? CHIPS[type];

  return words?.(nameIn(event), event);
}

function nameIn(event: Payload): string {
  const name = event.gifterDisplayName ||
    event.fromDisplayName ||
    event.supporterDisplayName ||
    event.displayName ||
    event.user;

  return String(name || 'Someone');
}

function setElement(slot: Slot, element: object | null): void {
  slot.element = element instanceof HTMLElement
    ? element
    : undefined;
}

function isOffscreen(slot: Slot): boolean {
  return slot.x >= bandWidth;
}

/** Where the next chip may start. A chip that rides once keeps the least room, so it shows soon. */
function endOf(slot: Slot, next: Slot): number {
  const gap = slot.once || next.once
    ? GAP
    : spacing;

  return slot.x + slot.width + gap;
}

function startBehind(slot: Slot | undefined, next: Slot): number {
  return slot
    ? Math.max(bandWidth, endOf(slot, next))
    : bandWidth;
}

/** A new chip goes before the chips that come round again; a test goes before every waiting chip. */
function add(chip: Chip, once: boolean, cameInAt: number): void {
  const slot: Slot = {
    key: ++lastKey,
    chip,
    cameInAt,
    x: bandWidth,
    width: 0,
    once,
    fresh: true,
  };

  const waiting = belt.findIndex((other) => isOffscreen(other) && (once || !other.fresh));

  const place = waiting < 0
    ? belt.length
    : waiting;

  slot.x = startBehind(belt[place - 1], slot);
  belt.splice(place, 0, slot);
  slots.value = [...slots.value, slot];
}

function drop(slot: Slot): void {
  belt = belt.filter((other) => other !== slot);
  slots.value = slots.value.filter((other) => other !== slot);
}

/** A chip on screen rides out first. */
function retire(slot: Slot): void {
  if (isOffscreen(slot)) {
    drop(slot);
  } else {
    slot.once = true;
  }
}

function retireOldest(): void {
  const kept = slots.value.filter((slot) => !slot.once);

  kept.slice(0, -Math.max(1, settings.count)).forEach(retire);
}

function measureBand(): void {
  bandWidth = band.value?.clientWidth ?? 0;
}

function measureChips(): void {
  for (const slot of belt) {
    slot.width = slot.element?.offsetWidth ?? slot.width;
  }
}

/** The loop is at least the band plus its widest chip, or a hole would show at the right. */
function loopSpacing(): number {
  const widths = belt.filter((slot) => !slot.once).map((slot) => slot.width);

  if (widths.length === 0)
    return GAP;

  const chips = widths.reduce((sum, width) => sum + width, 0);
  const shortest = bandWidth + Math.max(...widths) + GAP;

  return (Math.max(chips + widths.length * GAP, shortest) - chips) / widths.length;
}

/** A chip off screen closes up. A chip on screen never jumps: when it is too close, it waits. */
function move(slot: Slot, previous: Slot | undefined, step: number): void {
  const from = slot.x;

  slot.x -= step;

  if (previous && slot.x > bandWidth) {
    slot.x = startBehind(previous, slot);
  } else if (previous && slot.x < endOf(previous, slot)) {
    slot.x = Math.min(endOf(previous, slot), from);
  }

  if (slot.x < bandWidth) {
    slot.fresh = false;
  }
}

/** A chip that left on the left goes to the end of the row. */
function recycle(): void {
  const [first] = belt;

  if (!first || first.x + first.width >= 0) return;

  if (first.once) {
    drop(first);

    return;
  }

  belt.shift();
  first.x = startBehind(belt.at(-1), first);
  belt.push(first);
}

function draw(): void {
  for (const slot of belt) {
    slot.element?.style.setProperty('transform', `translateX(${slot.x}px)`);
  }
}

function frame(time: number): void {
  const passed = Math.min(time - (lastFrame || time), LONGEST_FRAME_MS);
  const step = ((settings.speed || DEFAULT_SPEED) * passed) / 1000;

  lastFrame = time;
  measureChips();
  spacing = loopSpacing();
  belt.forEach((slot, i) => move(slot, belt[i - 1], step));
  recycle();
  draw();
  frameRequest = requestAnimationFrame(frame);
}

/** A test from the dashboard rides across one time and never joins the real row. */
function onEvent(data: NnzJsonValue, type: string, meta?: NnzEventMeta): void {
  if (!settings.events.some((chosen) => chosen === type)) return;

  const event = typeof data === 'object' && data !== null && !Array.isArray(data)
    ? data
    : {};

  const chip = chipFor(type, event);

  if (!chip) return;

  const cameInAt = meta?.occurredAt
    ? Date.parse(meta.occurredAt)
    : Date.now();

  add(chip, meta?.test === true, cameInAt);
  retireOldest();
}

/** A lockdown started: the chips of the last minute can be from the raid, so they go. Older ones stay. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  const raidStart = Date.now() - RAID_LEAD_MS;

  slots.value.filter((slot) => slot.cameInAt >= raidStart).forEach(drop);
}

onMounted(() => {
  NomNomz.on('retract', onRetract);
  measureBand();

  if (band.value) {
    resize.observe(band.value);
  }

  frameRequest = requestAnimationFrame(frame);
  EVENT_TYPES.forEach((type) => NomNomz.on(type, onEvent));
});

onUnmounted(() => {
  cancelAnimationFrame(frameRequest);
  resize.disconnect();
  NomNomz.off('retract', onRetract);
  EVENT_TYPES.forEach((type) => NomNomz.off(type, onEvent));
});
</script>

<template>
  <div ref="band" class="nnz-widget nnz-ticker" :style="[verticalStyle, horizontalStyle, maxHeightStyle]">
    <!-- The slot moves and the pill inside it is drawn by the theme. -->
    <span
      v-for="slot in slots"
      :key="slot.key"
      :ref="(element) => setElement(slot, element)"
      class="slot"
      :style="{ transform: `translateX(${slot.x}px)` }"
    >
      <span class="nnz-pill chip">
        <span class="icon nnz-accent-text">{{ slot.chip.icon }}</span><span class="text">{{ slot.chip.text }}</span>
      </span>
    </span>
  </div>
</template>

<style scoped>
/* All chips share one grid cell, so the band is exactly one chip tall; each chip is placed by its own transform. */
.nnz-ticker {
  position: absolute;
  display: grid;
  overflow: hidden;
  transform: translate(var(--tx), var(--ty));
  /* Room above and below for the look's shadow, which the clip would cut flat; the margin keeps the band in place. */
  --room: calc(var(--nnz-shadow-reach, 0.5rem) + 0.375rem);
  padding-block: var(--room);
  margin-block: calc(var(--room) * -1);
  /* A chip scrolls in and out through a soft fade at each end, never past a hard cut. */
  mask-image: linear-gradient(to right, transparent, black 8%, black 92%, transparent);
}
.slot {
  grid-area: 1 / 1;
  justify-self: start;
  display: inline-flex;
  will-change: transform;
}
.chip {
  display: inline-flex;
  align-items: center;
  gap: 0.725rem;
  white-space: nowrap;
  padding-top: 0.544rem;
  padding-bottom: 0.544rem;
  font-size: 1.359rem;
  font-weight: 700;
}
.icon {
  font-size: 1.269rem;
}
</style>
