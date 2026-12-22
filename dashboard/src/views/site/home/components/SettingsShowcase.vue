<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor's best trick, to play with (Stoney, 2026-12-22: "showcase the live widget settings config, like the
// defined settings, like adding and removing, that it actually live updates them"). On the left the settings an
// overlay declares in its code, one line each; on the right the dashboard's own settings form, drawn from the lines
// that are in. A click takes a line out or puts it back, and the form follows. It plays itself once, line by line.
import { useIntervalFn, usePreferredReducedMotion } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { WidgetSettingsField } from '@/api/widgets';
import SettingsForm from '@/views/dashboard/overlays/components/SettingsForm.vue';

import CodeLine from '../../components/CodeLine.vue';
import { CODE_COLORS, useCodeTokens } from '../../components/codeTokens';
import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';

const { t } = useI18n();

type Line = {
  key: string;
  code: string;
  field: Omit<WidgetSettingsField, 'key' | 'group' | 'label'>;
};

// One setting per line, written with the bot's real calls. Code, not words, so only the label is translated.
const lines = computed<Line[]>(() => [
  {
    key: 'showArt',
    code: `field.toggle(true, { label: '${t('site.home.settingsDemo.showArt')}' }),`,
    field: { type: 'bool', default: true },
  },
  {
    key: 'accentColor',
    code: 'field.color(\'#d4ff3a\'),',
    field: { type: 'color', default: '#d4ff3a' },
  },
  {
    key: 'layout',
    code: 'field.select(\'pill\', { pill: \'Pill\', card: \'Card\' }),',
    field: {
      type: 'select',
      default: 'pill',
      options: [
        { value: 'pill', label: { key: '', text: 'Pill' } },
        { value: 'card', label: { key: '', text: 'Card' } },
      ],
    },
  },
  {
    key: 'showTime',
    code: 'field.number(60, { min: 5, max: 300 }),',
    field: {
      type: 'number',
      default: 60,
      min: 5,
      max: 300,
    },
  },
]);
const OPENING = 'const settings = NomNomz.defineSettings({';
const CLOSING = '});';
// The whole block is colored as one piece of TypeScript; line 0 opens it and the last line closes it.
const colored = useCodeTokens(
  () => [OPENING, ...lines.value.map((line) => `  ${line.key}: ${line.code}`), CLOSING].join('\n'),
  'typescript',
);

// One line of the colored block; the template asks by number and guards nothing itself.
function coloredLine(at: number) {
  return colored.value[at] ?? [];
}

const reduced = usePreferredReducedMotion();
// With reduced motion nothing plays itself: every line starts in.
const written = ref<string[]>(
  reduced.value === 'reduce'
    ? lines.value.map((line) => line.key)
    : [],
);
// The line that last came in; its arrow shows which field it became.
const latest = ref<string>();

const fields = computed<WidgetSettingsField[]>(() =>
  lines.value
    .filter((line) => written.value.includes(line.key))
    .map((line) => ({
      ...line.field,
      key: line.key,
      group: { key: '', text: t('site.home.settingsDemo.group') },
      label: {
        key: '',
        text: line.key === 'showArt'
          ? t('site.home.settingsDemo.showArt')
          : null,
      },
    })));

const links = computed<PointerLink[]>(() =>
  latest.value && written.value.includes(latest.value)
    ? [{
        // From the end of the line's own text to the front of its row, so the line never crosses either of them.
        from: `[data-line-text="${latest.value}"]`,
        to: `[data-setting="${latest.value}"]`,
        // It bows away from the hint box above the code.
        bend: 0.18,
        anchor: 'sides',
      }]
    : []);

// It keeps playing until the visitor clicks a line: a missing line comes in, and once all are in, the next line in
// turn goes out again, so both halves of the trick show without a click (Stoney, 2026-12-22: "the information needs
// to be a little bit more clear").
let turn = 0;

const { pause } = useIntervalFn(() => {
  const missing = lines.value.find((line) => !written.value.includes(line.key));
  const leaving = lines.value[turn % lines.value.length];

  if (missing) {
    written.value = [...written.value, missing.key];
    latest.value = missing.key;
  } else if (leaving) {
    written.value = written.value.filter((key) => key !== leaving.key);
    latest.value = undefined;
    turn += 1;
  }
}, 1600, { immediate: reduced.value !== 'reduce' });

function toggle(key: string): void {
  pause();
  latest.value = key;

  written.value = written.value.includes(key)
    ? written.value.filter((other) => other !== key)
    : [...written.value, key];
}

const labels = computed(() => ({
  title: t('site.home.settingsDemo.formTitle'),
  unsaved: t('site.home.settingsDemo.unsaved'),
  allSaved: t('site.home.settingsDemo.allSaved'),
  saved: t('site.home.settingsDemo.saved'),
  failed: t('site.home.settingsDemo.failed'),
  save: t('site.home.settingsDemo.save'),
}));

// The demo stores nothing: a save always goes well.
async function save(): Promise<void> {
  await Promise.resolve();
}
</script>

<template>
  <div
    class="relative grid grid-cols-[minmax(0,1fr)] items-center gap-x-12 gap-y-6 lg:grid-cols-[minmax(0,1.25fr)_minmax(0,0.75fr)]"
    data-settings-demo
  >
    <PointerArrows :links="links" class="max-lg:hidden" />
    <div class="flex flex-col gap-[clamp(0.75rem,2.5svh,1.5rem)]">
      <h3 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight lg:text-[clamp(2.25rem,6svh,4rem)]">
        {{ t('site.home.settingsDemo.title') }}
      </h3>
      <p class="max-w-[46ch] text-balance text-(--brand-muted)">{{ t('site.home.settingsDemo.body') }}</p>
      <div class="mt-2 flex flex-wrap items-end justify-between gap-3">
        <p class="brand-shout -rotate-2 text-lg">{{ t('site.home.settingsDemo.codeLabel') }}</p>
        <p class="brand-print rotate-1 px-3 py-1.5 text-sm font-extrabold" data-settings-hint>
          {{ t('site.home.settingsDemo.hint') }}
        </p>
      </div>
      <div
        class="code brand-ink scrollbar-none -rotate-1 overflow-x-auto p-4 font-mono"
        :style="{ background: CODE_COLORS.background, color: CODE_COLORS.text }"
      >
        <CodeLine :tokens="coloredLine(0)" class="px-2" />
        <!-- list-order: the settings in the order the overlay's code declares them -->
        <button
          v-for="(line, index) in lines"
          :key="line.key"
          type="button"
          data-demo
          :data-line="line.key"
          :aria-pressed="written.includes(line.key)"
          class="line"
          :class="{ 'is-out': !written.includes(line.key) }"
          @click="toggle(line.key)"
        >
          <CodeLine :tokens="coloredLine(index + 1)" class="w-fit" :data-line-text="line.key" />
        </button>
        <CodeLine :tokens="coloredLine(lines.length + 1)" class="px-2" />
      </div>
      <p class="text-balance text-xs text-(--brand-muted)">{{ t('site.home.settingsDemo.note') }}</p>
    </div>
    <div class="flex flex-col gap-4 lg:ml-[8%]">
      <p class="brand-shout rotate-1 text-lg">{{ t('site.home.settingsDemo.formLabel') }}</p>
      <div class="form brand-sticker rotate-1 p-2" data-settings-form>
        <p class="mb-2 px-3 pt-2 font-extrabold">{{ t('site.home.settingsDemo.formTitle') }}</p>
        <SettingsForm
          :fields="fields"
          :saved="{}"
          owner="demo"
          can-write
          embedded
          :labels="labels"
          :save="save"
        >
          <p class="text-sm text-(--brand-card-muted)">{{ t('site.home.settingsDemo.empty') }}</p>
        </SettingsForm>
      </div>
    </div>
  </div>
</template>

<style scoped>
.code {
  font-size: clamp(0.72rem, 1.7svh, 0.95rem);
  line-height: 1.8;
}
/* A line of code is the control: it lights up under the pointer, and a line that is out is struck and dim. */
.line {
  display: block;
  width: 100%;
  padding: 0.1rem 0.5rem;
  cursor: pointer;
  border-radius: calc(var(--radius-xl) - 1rem);
  text-align: left;
  transition: background-color 150ms ease, opacity 150ms ease;
}
.line:hover,
.line:focus-visible {
  background: color-mix(in srgb, var(--brand-paper) 12%, transparent);
}
.line.is-out {
  opacity: 0.4;
  text-decoration: line-through;
}
/* The form keeps a steady height, so the screen does not jump while lines come and go. */
.form {
  min-height: clamp(16rem, 48svh, 26rem);
  /* The form's own groups set the curve (--radius-xl); the card around them adds its padding and border to it. */
  border-radius: calc(var(--radius-xl) + 0.5rem + 4px);
  display: flex;
  flex-direction: column;
}
/* The form fills the card, with its save bar on the card's bottom edge. In the dashboard that bar sticks to the
   bottom of the window; here it would float over the demo and be cut off (Stoney, 2026-12-22), so it stays put. */
.form :deep([data-slot='panel-card']) {
  flex: 1;
  height: auto;
}
.form :deep([data-slot='panel-card-footer']) {
  position: static;
  margin-top: auto;
  /* The bar lies on the card's own surface: a gray box with square corners does not follow the card's curve.
     The button's curve (0.75rem) plus this padding and the card's own gives the card's inner curve. */
  padding: calc(var(--radius-xl) - 0.75rem);
  border: 0;
  background: none;
}
</style>
