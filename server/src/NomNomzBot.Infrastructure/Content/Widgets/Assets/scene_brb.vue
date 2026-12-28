<!--
  Be Right Back
  A full-screen scene for a break, with your own words and three dots that keep it alive.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .dot and change width from 1.5rem to 3rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The full-screen look (.nnz-scene) comes from the theme; the style part here only holds what is special to this scene.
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
  line: field.text('Be right back', {
    label: 'Big line',
    section: 'Content',
  }),
  note: field.text('Stretch your legs and get some water.', {
    label: 'Small line',
    help: 'Leave it empty to hide it.',
    section: 'Content',
  }),
  fillScreen: field.toggle(true, {
    label: 'Fill the background',
    help: 'Turn it off to show your own video or picture from OBS behind the card.',
    section: 'Appearance',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});
</script>

<template>
  <div class="nnz-widget nnz-scene" :class="{ 'is-filled': settings.fillScreen }" :data-anchor="settings.anchor">
    <div class="nnz-card nnz-tilt nnz-enter nnz-scene-card">
      <div v-if="settings.line" class="nnz-title nnz-scene-line" :data-long="settings.line.length > 60 || undefined">{{ settings.line }}</div>
      <div class="dots">
        <span v-for="dot in 3" :key="dot" class="dot" />
      </div>
      <div v-if="settings.note" class="nnz-sub nnz-scene-note">{{ settings.note }}</div>
    </div>
  </div>
</template>

<style scoped>
.dots {
  display: flex;
  gap: 1rem;
  padding: 0.75rem 0;
}
.dot {
  width: 1.5rem;
  aspect-ratio: 1;
  border-radius: 50%;
  background: var(--nnz-fill);
  animation: hop 2.4s ease-in-out infinite;
}
.dot:nth-child(2) {
  animation-delay: 0.2s;
}
.dot:nth-child(3) {
  animation-delay: 0.4s;
}
@keyframes hop {
  0%,
  50%,
  100% {
    translate: 0 0;
  }
  25% {
    translate: 0 -0.75rem;
  }
}
@media (prefers-reduced-motion: reduce) {
  .dot {
    animation: none;
  }
}
</style>
