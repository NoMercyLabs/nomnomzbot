<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A window capture on the canvas: the captured window never reaches the dashboard, so it draws as the app it
// captures. Window chrome with the source name, and the app's layout in plain blocks from the theme tokens.
import type { AppLayout } from './captureLook';

defineProps<{
  name: string;
  app: AppLayout;
}>();

// Text lines drawn as bars of these widths (percent), so a layout reads as text without real words.
const LINES = [72, 54, 88, 40, 66, 80, 48, 60] as const;
const CODE_LINES = [
  [0, 38],
  [4, 56],
  [8, 44],
  [8, 62],
  [4, 20],
  [0, 10],
  [0, 46],
  [4, 70],
  [8, 34],
  [4, 18],
  [0, 8],
] as const;
const TILES = 8;
const MESSAGES = 6;
</script>

<template>
  <div class="flex size-full flex-col overflow-hidden rounded-lg border bg-background" :data-ve-app="app">
    <!-- The window's title bar: the source name and the window controls. -->
    <div class="flex h-12 shrink-0 items-center gap-3 border-b bg-card px-4">
      <span class="truncate text-xl font-medium text-foreground">{{ name }}</span>
      <span class="flex-1" />
      <span v-for="control in 3" :key="control" class="size-3 rounded-full bg-muted-foreground/40" />
    </div>

    <div v-if="app === 'music'" class="flex min-h-0 flex-1 flex-col">
      <div class="flex min-h-0 flex-1">
        <div class="flex w-1/5 flex-col gap-4 border-r bg-card p-5">
          <span v-for="width in LINES.slice(0, 6)" :key="width" class="h-3 rounded-full bg-muted" :style="{ width: `${width}%` }" />
        </div>
        <div class="grid flex-1 grid-cols-4 content-start gap-5 p-6">
          <div v-for="tile in TILES" :key="tile" class="flex flex-col gap-2">
            <span class="aspect-square rounded-md bg-muted" />
            <span class="h-3 w-3/4 rounded-full bg-muted-foreground/30" />
          </div>
        </div>
      </div>
      <!-- The player bar: cover, title, and the song's progress. -->
      <div class="flex h-20 shrink-0 items-center gap-4 border-t bg-card px-5">
        <span class="size-12 rounded-sm bg-muted" />
        <span class="flex w-1/5 flex-col gap-2">
          <span class="h-3 w-4/5 rounded-full bg-muted-foreground/40" />
          <span class="h-3 w-1/2 rounded-full bg-muted" />
        </span>
        <span class="relative h-2 flex-1 rounded-full bg-muted">
          <span class="absolute inset-y-0 left-0 w-2/5 rounded-full bg-foreground/60" />
        </span>
      </div>
    </div>

    <div v-else-if="app === 'browser'" class="flex min-h-0 flex-1 flex-col">
      <div class="flex h-14 shrink-0 items-center gap-3 border-b bg-card px-4">
        <span v-for="button in 3" :key="button" class="size-5 rounded-full bg-muted" />
        <span class="h-8 flex-1 rounded-full bg-muted" />
      </div>
      <div class="flex min-h-0 flex-1 flex-col gap-6 p-8">
        <span class="h-40 shrink-0 rounded-lg bg-muted" />
        <div class="grid grid-cols-3 gap-6">
          <div v-for="card in 3" :key="card" class="flex flex-col gap-3 rounded-lg border p-4">
            <span class="aspect-video rounded-sm bg-muted" />
            <span v-for="width in LINES.slice(card, card + 3)" :key="width" class="h-3 rounded-full bg-muted-foreground/30" :style="{ width: `${width}%` }" />
          </div>
        </div>
      </div>
    </div>

    <div v-else-if="app === 'chat'" class="flex min-h-0 flex-1">
      <div class="flex w-1/4 flex-col gap-4 border-r bg-card p-4">
        <span v-for="width in LINES.slice(0, 6)" :key="width" class="flex items-center gap-3">
          <span class="size-8 shrink-0 rounded-full bg-muted" />
          <span class="h-3 rounded-full bg-muted-foreground/30" :style="{ width: `${width}%` }" />
        </span>
      </div>
      <div class="flex flex-1 flex-col gap-4 p-6">
        <span
          v-for="message in MESSAGES"
          :key="message"
          class="h-10 rounded-lg bg-muted"
          :class="message % 2 === 0 ? 'w-1/2 self-end' : 'w-3/5'"
        />
        <span class="flex-1" />
        <span class="h-12 shrink-0 rounded-full border bg-card" />
      </div>
    </div>

    <div v-else-if="app === 'code'" class="flex min-h-0 flex-1 flex-col">
      <div class="flex min-h-0 flex-1">
        <div class="flex w-1/5 flex-col gap-3 border-r bg-card p-4">
          <span v-for="width in LINES" :key="width" class="h-3 rounded-full bg-muted" :style="{ width: `${width}%` }" />
        </div>
        <div class="flex flex-1 flex-col gap-3 p-5">
          <span
            v-for="([indent, width], line) in CODE_LINES"
            :key="line"
            class="h-3 rounded-full bg-muted-foreground/30"
            :style="{ marginLeft: `${indent}%`, width: `${width}%` }"
          />
        </div>
      </div>
      <span class="h-7 shrink-0 border-t bg-card" />
    </div>

    <div v-else class="flex min-h-0 flex-1 flex-col gap-5 p-6">
      <span class="h-10 shrink-0 rounded-md bg-card" />
      <div class="grid flex-1 grid-cols-2 gap-5">
        <span class="rounded-lg bg-muted" />
        <span class="flex flex-col gap-3">
          <span v-for="width in LINES" :key="width" class="h-3 rounded-full bg-muted-foreground/30" :style="{ width: `${width}%` }" />
        </span>
      </div>
    </div>
  </div>
</template>
