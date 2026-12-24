<!--
  Raffle
  The live raffle: who bought tickets, the growing pot, and a reel that spins to the winner.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .count and change font-size from 3.081rem to 5.8rem.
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
  hideAfterMs: field.number(12000, {
    label: 'Hide after (ms)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type GameFrame =
  | NnzWidgetEventMap['game.lobby'] |
  NnzWidgetEventMap['game.resolved'] |
  NnzWidgetEventMap['game.running'];

/** The height of one name on the reel, in rem. The style has the same number. */
const ROW = 4.35;
const SPINS = 4;
const DRAW_MS = 2600;
const DEFAULT_HIDE_MS = 12000;

const visible = ref(false);
const phase = ref<'lobby' | 'resolved'>('lobby');
const pot = ref(0);
const entrants = ref<NnzGameRosterEntry[]>([]);
const results = ref<NnzGameResultRow[]>([]);
const winner = ref('');
const lobbyEndsAt = ref(0);
const now = ref(Date.now());
const drawn = ref(false);
let hideTimer: number | undefined;
let clockTimer: number | undefined;
let drawTimer: number | undefined;

const lobbyLeft = computed(() => Math.max(0, Math.ceil((lobbyEndsAt.value - now.value) / 1000)));

/** Every name a few times over, with the winner last, so the reel stops on them. */
const reel = computed(() => {
  const names = results.value.map((result) => result.player);
  const spins = Array.from({ length: SPINS }, () => names);

  return [...spins.flat(), winner.value];
});

const reelStyle = computed(() => ({
  '--stop': `translateY(-${(reel.value.length - 1) * ROW}rem)`,
  animationDuration: `${DRAW_MS}ms`,
}));

const winnerStake = computed(() => results.value.find((result) => result.won)?.stake ?? 0);

/** A share of the pot is the chance to win. */
function chance(stake: number): number {
  return pot.value > 0
    ? Math.round((stake / pot.value) * 100)
    : 0;
}

function hide(): void {
  visible.value = false;
}

function endDraw(): void {
  drawn.value = true;
}

function open(lobbySeconds: number): void {
  window.clearTimeout(drawTimer);
  window.clearTimeout(hideTimer);
  pot.value = 0;
  drawn.value = false;
  entrants.value = [];
  results.value = [];
  winner.value = '';
  lobbyEndsAt.value = Date.now() + (lobbySeconds || 0) * 1000;
}

function join(frame: NnzGameJoinFrame): void {
  pot.value = frame.pot || pot.value;
  entrants.value = frame.entrants ?? entrants.value;
}

function draw(frame: NnzGameResultsFrame): void {
  window.clearTimeout(drawTimer);
  window.clearTimeout(hideTimer);
  pot.value = frame.pot || pot.value;
  winner.value = frame.winner ?? '';
  results.value = frame.results;
  drawn.value = false;
  drawTimer = window.setTimeout(endDraw, DRAW_MS);
  hideTimer = window.setTimeout(hide, (settings.hideAfterMs || DEFAULT_HIDE_MS) + DRAW_MS);
}

function onFrame(frame: GameFrame): void {
  if (frame.kind === 'round_open') {
    open(frame.lobbySeconds);
  } else if (frame.kind === 'join') {
    join(frame);
  } else if (frame.kind === 'results') {
    draw(frame);
  } else {
    return;
  }

  visible.value = true;

  phase.value = frame.kind === 'results'
    ? 'resolved'
    : 'lobby';
}

function tick(): void {
  now.value = Date.now();
}

onMounted(() => {
  clockTimer = window.setInterval(tick, 250);
  NomNomz.on('game.lobby', onFrame);
  NomNomz.on('game.running', onFrame);
  NomNomz.on('game.resolved', onFrame);
});

onUnmounted(() => {
  window.clearInterval(clockTimer);
  window.clearTimeout(drawTimer);
  window.clearTimeout(hideTimer);
  NomNomz.off('game.lobby', onFrame);
  NomNomz.off('game.running', onFrame);
  NomNomz.off('game.resolved', onFrame);
});
</script>

<template>
  <Transition name="nnz">
    <div v-if="visible" class="nnz-widget nnz-card nnz-placed nnz-raffle" :data-anchor="settings.anchor">
      <div class="head">
        <span class="nnz-chip title">Raffle</span>
        <span v-if="phase === 'lobby'" class="nnz-sub hint">Type <b class="nnz-accent-text">!raffle &lt;amount&gt;</b> to buy tickets</span>
        <span v-else-if="!drawn" class="nnz-sub hint">Drawing a winner</span>
        <span v-else class="nnz-sub hint">The winner takes the whole pot</span>
        <span v-if="phase === 'lobby' && lobbyLeft > 0" class="nnz-title count">{{ lobbyLeft }}<small>s</small></span>
      </div>

      <div class="stage">
        <div class="potbox">
          <span class="nnz-sub label">Pot</span>
          <span class="nnz-title potnum">{{ pot }}</span>
        </div>

        <div v-if="phase === 'lobby'" class="tickets" :style="settings.maxHeight > 0 ? { maxHeight: `${settings.maxHeight}px`, overflowY: 'hidden' } : undefined">
          <span v-for="entrant in entrants" :key="entrant.player" class="chip in">
            {{ entrant.player }} <b>{{ chance(entrant.stake) }}%</b>
          </span>
          <span v-if="entrants.length === 0" class="nnz-sub">No tickets yet. More points, better odds.</span>
        </div>

        <div v-else class="draw">
          <div class="window" :class="{ landed: drawn }">
            <div class="strip" :style="reelStyle">
              <div v-for="(name, i) in reel" :key="i" class="name">{{ name }}</div>
            </div>
          </div>
          <div class="nnz-sub foot" :class="{ shown: drawn }">
            Won <b class="nnz-accent-text">{{ pot }}</b> with {{ chance(winnerStake) }}% of the tickets
          </div>
        </div>
      </div>
    </div>
  </Transition>
</template>

<style scoped>
.nnz-raffle {
  width: 65.25rem;
}
.head {
  display: flex;
  align-items: flex-start;
  gap: 0.906rem;
  margin-bottom: 1.087rem;
}
.title {
  margin-bottom: 0;
}
.hint {
  align-self: center;
  margin: 0;
  flex: 1;
}
.count {
  flex: none;
  font-size: 3.081rem;
  font-weight: 900;
  line-height: 1;
  margin: 0;
  font-variant-numeric: tabular-nums;
}
.count small {
  font-size: 1.45rem;
  margin-left: 0.091rem;
}
.stage {
  display: flex;
  gap: 1.631rem;
  align-items: center;
}
.potbox {
  flex: none;
  min-width: 12.688rem;
  padding: 1.087rem 1.45rem;
  border-radius: var(--nnz-radius-inner);
  background: var(--nnz-track);
  text-align: center;
}
.label {
  margin: 0;
  display: block;
}
.potnum {
  font-size: 3.625rem;
  font-weight: 900;
  line-height: 1.05;
  margin: 0;
  font-variant-numeric: tabular-nums;
}
.tickets {
  flex: 1;
  display: flex;
  flex-wrap: wrap;
  gap: 0.544rem;
}
.tickets b {
  color: var(--nnz-muted);
  font-variant-numeric: tabular-nums;
}
.draw {
  flex: 1;
  min-width: 0;
}
.window {
  height: 4.35rem;
  overflow: hidden;
  border-radius: var(--nnz-radius-inner);
  border: 0.181rem solid var(--nnz-track);
  transition: border-color 300ms;
}
.window.landed {
  border-color: var(--nnz-accent);
}
.strip {
  animation-name: spin-reel;
  animation-timing-function: cubic-bezier(0.12, 0.8, 0.2, 1);
  animation-fill-mode: forwards;
}
.name {
  height: 4.35rem;
  line-height: 4.35rem;
  padding: 0 1.269rem;
  font-size: 2.356rem;
  font-weight: 900;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  color: var(--nnz-text);
}
.foot {
  margin: 0.725rem 0 0;
  opacity: 0;
  transition: opacity 400ms;
}
.foot.shown {
  opacity: 1;
}
.chip {
  font-size: 1.178rem;
  font-weight: 700;
  padding: 0.362rem 0.906rem;
  border-radius: var(--nnz-radius-inner);
  background: var(--nnz-track);
  color: var(--nnz-text);
}
.chip.in {
  animation: pop 260ms ease-out;
}
@keyframes spin-reel {
  from { transform: translateY(0); }
  to { transform: var(--stop); }
}
@keyframes pop {
  from { transform: scale(0.6); opacity: 0; }
}
@media (prefers-reduced-motion: reduce) {
  .strip { animation-duration: 1ms !important; }
  .chip.in { animation: none; }
}
</style>
