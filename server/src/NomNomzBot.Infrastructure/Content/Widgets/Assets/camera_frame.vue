<!--
  Camera Frame
  A frame to lay over your camera in OBS, with your name on it. The middle stays empty, so your camera shows.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .label and change font-size from 1.375rem to 2rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';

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
  width: field.number(480, {
    label: 'Camera width (px)',
    help: 'The width of the open middle. Use the width your camera has in OBS.',
    section: 'Content',
    min: 160,
    max: 1920,
    step: 1,
  }),
  height: field.number(270, {
    label: 'Camera height (px)',
    help: 'The height of the open middle. Use the height your camera has in OBS.',
    section: 'Content',
    min: 90,
    max: 1080,
    step: 1,
  }),
  label: field.text('', {
    label: 'Name on the frame',
    help: 'Shown at the bottom of the frame. Leave it empty to hide it.',
    section: 'Content',
  }),
  corners: field.select('theme', {
    theme: 'Like the theme',
    square: 'Square',
    round: 'Round',
    circle: 'Circle',
  }, {
    label: 'Corners',
    help: 'For a circle, also give the camera in OBS a round mask.',
    section: 'Appearance',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const PX_PER_REM = 16;

const opening = computed(() => ({
  width: `${settings.width / PX_PER_REM}rem`,
  height: `${settings.height / PX_PER_REM}rem`,
}));
</script>

<template>
  <div class="nnz-widget nnz-placed frame" :class="settings.corners" :data-anchor="settings.anchor" :style="opening">
    <span v-if="settings.label" class="nnz-chip label">{{ settings.label }}</span>
  </div>
</template>

<style scoped>
/* The opening is the content box; the band around it is the padding, painted by ::before so the middle stays empty. */
.frame {
  --band: 0.75rem;
  --corner: var(--nnz-radius);
  box-sizing: content-box;
  padding: var(--band);
  border: var(--nnz-border);
  border-radius: var(--corner);
  box-shadow: var(--nnz-shadow);
  pointer-events: none;
}
.frame::before {
  content: '';
  position: absolute;
  inset: 0;
  border: var(--band) solid var(--nnz-surface);
  border-radius: max(0px, calc(var(--corner) - var(--nnz-border-width)));
}
.square {
  --corner: 0rem;
}
.round {
  --corner: 2.5rem;
}
.circle,
.circle::before {
  border-radius: 50%;
}
/* A long name wraps and grows up, so it never leaves the frame. */
.label {
  position: absolute;
  bottom: 0;
  left: 50%;
  translate: -50% 0;
  box-sizing: border-box;
  width: max-content;
  max-width: 80%;
  margin: 0;
  font-size: 1.375rem;
  line-height: 1.15;
  text-align: center;
  overflow-wrap: anywhere;
}
</style>
