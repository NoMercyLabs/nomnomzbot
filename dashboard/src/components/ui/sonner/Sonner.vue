<script lang="ts" setup>
import type { ToasterProps } from 'vue-sonner'

import {
  CircleCheckIcon,
  InfoIcon,
  Loader2Icon,
  OctagonXIcon,
  TriangleAlertIcon,
  XIcon,
} from '@lucide/vue'
import { reactiveOmit } from '@vueuse/core'
import { DismissableLayerBranch } from 'reka-ui'
import { Toaster as Sonner } from 'vue-sonner'
import 'vue-sonner/style.css'
import { cn } from '@/lib/utils'

const props = defineProps<ToasterProps>()
const delegatedProps = reactiveOmit(props, 'class', 'toastOptions', 'offset')

// The page body pads 24px (PageBody p-6) and its panels pad 24px more; the toast sits on that inner edge,
// in line with the page content, instead of on the panel's own border (Stoney, 2026-12-15).
const pageInset = '48px'
</script>

<template>
  <!-- An open dialog takes the pointer away from everything outside it. A toast stays pressable there (its Undo),
       and pressing it does not close the dialog. -->
  <DismissableLayerBranch class="contents">
    <Sonner
      :class="cn('toaster group', props.class)"
      :style="{
        '--normal-bg': 'color-mix(in oklch, var(--foreground) 6%, var(--popover))',
        '--normal-text': 'var(--popover-foreground)',
        '--normal-border': 'color-mix(in oklch, var(--foreground) 16%, var(--popover))',
        '--border-radius': 'var(--radius)',
        '--gray2': 'color-mix(in oklab, var(--popover) 90%, transparent)',
        '--gray3': 'var(--border)',
        '--gray4': 'var(--border)',
        '--gray5': 'var(--border)',
        '--gray12': 'var(--popover-foreground)',
      }"
      :offset="props.offset ?? pageInset"
      :toast-options="props.toastOptions ?? {
        classes: {
          toast: 'pointer-events-auto rounded-2xl shadow-lg',
          description: 'text-muted-foreground!',
        },
      }"
      v-bind="delegatedProps"
    >
      <template #success-icon>
        <CircleCheckIcon class="size-4" />
      </template>
      <template #info-icon>
        <InfoIcon class="size-4" />
      </template>
      <template #warning-icon>
        <TriangleAlertIcon class="size-4" />
      </template>
      <template #error-icon>
        <OctagonXIcon class="size-4" />
      </template>
      <template #loading-icon>
        <div>
          <Loader2Icon class="size-4 animate-spin" />
        </div>
      </template>
      <template #close-icon>
        <XIcon class="size-4" />
      </template>
    </Sonner>
  </DismissableLayerBranch>
</template>
