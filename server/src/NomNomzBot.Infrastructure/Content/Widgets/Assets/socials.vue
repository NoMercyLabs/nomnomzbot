<!-- SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0  (c) NoMercy Labs -->
<!-- The streamer's social accounts, one at a time. -->
<script setup lang="ts">
import { computed, onUnmounted, ref, watch } from 'vue';

const settings = NomNomz.defineSettings({
  handles: field.json<({ label?: string; handle?: string } | null)[]>([], { section: 'content' }),
  rotateMs: field.number(8000, {
    section: 'behaviour',
    min: 0,
    step: 500,
  }),
  accentColor: field.color('', { section: 'appearance' }),
});
const shared = NomNomz.settings;

const SHORTEST_TURN_MS = 1500;
const DEFAULT_TURN_MS = 8000;

const turn = ref(0);
let rotator: number | undefined;

const accounts = computed(() => settings.handles
  .map((account) => ({ label: account?.label ?? '', handle: account?.handle ?? '' }))
  .filter((account) => account.handle));
const current = computed(() => accounts.value[turn.value % accounts.value.length]);

function next(): void {
  turn.value += 1;
}

function restart(): void {
  const turnMs = settings.rotateMs || DEFAULT_TURN_MS;

  window.clearInterval(rotator);
  turn.value = 0;
  rotator = window.setInterval(next, Math.max(SHORTEST_TURN_MS, turnMs));
}

watch([accounts, () => settings.rotateMs], restart, { immediate: true });

onUnmounted(() => {
  window.clearInterval(rotator);
});
</script>

<template>
  <div class="nnz-widget nnz-placed nnz-socials" :data-anchor="shared.anchor">
    <Transition name="nnz" mode="out-in">
      <div v-if="current" :key="current.label + current.handle" class="nnz-pill nnz-tilt">
        <span v-if="current.label" class="nnz-chip label">{{ current.label }}</span>
        <span class="nnz-title handle">{{ current.handle }}</span>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.label {
  margin-bottom: 0;
}
.handle {
  font-size: 20px;
  white-space: nowrap;
}
</style>
