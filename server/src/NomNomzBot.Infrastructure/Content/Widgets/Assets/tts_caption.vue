<!--
  Speech caption
  Who speaks and what they say, while a spoken message plays. The SDK plays the sound on this same page.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .wave and change width from 0.362rem to 1.087rem.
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
  showText: field.toggle(true, {
    label: 'Show caption text',
    section: 'Content',
  }),
  voiceLabel: field.toggle(false, {
    label: 'Show voice label',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const SHORTEST_READ_MS = 3000;
const READ_MS_PER_LETTER = 55;

const active = ref(false);
const text = ref('');
const voice = ref('');
const user = ref('');
let hideTimer: number | undefined;

function hide(): void {
  active.value = false;
}

function readTime(): number {
  return Math.max(SHORTEST_READ_MS, text.value.length * READ_MS_PER_LETTER);
}

function onSpeak(speech: NnzWidgetEventMap['tts_speak']): void {
  text.value = speech.text || '';
  voice.value = speech.voice || '';
  user.value = speech.user || '';
  active.value = true;
  window.clearTimeout(hideTimer);
  hideTimer = window.setTimeout(hide, Number(speech.durationMs) || readTime());
}

/** A lockdown started: the audio stops, so its caption goes too. */
function onRetract(data: NnzWidgetEventMap['retract']): void {
  if (data?.reason !== 'lockdown') return;

  window.clearTimeout(hideTimer);
  hide();
}

onMounted(() => {
  NomNomz.on('tts_speak', onSpeak);
  NomNomz.on('retract', onRetract);
});

onUnmounted(() => {
  window.clearTimeout(hideTimer);
  NomNomz.off('retract', onRetract);
  NomNomz.off('tts_speak', onSpeak);
});
</script>

<template>
  <div v-if="active" class="nnz-widget nnz-pill nnz-enter nnz-placed nnz-ttscaption" :data-anchor="settings.anchor">
    <span class="indicator">
      <span class="wave w1" /><span class="wave w2" /><span class="wave w3" />
    </span>
    <span class="speaker">
      {{ user || 'TTS' }}<span v-if="settings.voiceLabel && voice" class="nnz-sub voice">({{ voice }})</span>
    </span>
    <span v-if="settings.showText && text" class="caption">{{ text }}</span>
  </div>
</template>

<style scoped>
.nnz-ttscaption {
  display: flex;
  max-width: 63.438rem;
  pointer-events: none;
}
.indicator {
  display: inline-flex;
  align-items: flex-end;
  gap: 0.272rem;
  height: 1.631rem;
  flex: none;
}
.wave {
  width: 0.362rem;
  border-radius: var(--nnz-radius-inner);
  background: var(--nnz-accent);
  animation: nnz-wave 0.9s ease-in-out infinite;
}
.w1 { height: 0.725rem; }
.w2 { height: 1.45rem; animation-delay: 0.15s; }
.w3 { height: 0.997rem; animation-delay: 0.3s; }
@keyframes nnz-wave {
  0%, 100% { transform: scaleY(0.5); }
  50% { transform: scaleY(1); }
}
.speaker {
  flex: none;
  font-size: 1.269rem;
  font-weight: 800;
}
.voice {
  margin-left: 0.362rem;
  font-size: 1.087rem;
}
.caption {
  min-width: 0;
  font-size: 1.45rem;
  line-height: 1.4;
  word-break: break-word;
}
</style>
