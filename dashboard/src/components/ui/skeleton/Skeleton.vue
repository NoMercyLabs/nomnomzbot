<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { useDelayedBusy } from '@/composables/useDelayedBusy'
import { cn } from '@/lib/utils'

interface SkeletonProps {
  class?: HTMLAttributes['class']
}

const props = defineProps<SkeletonProps>()

// It holds its place from the start and shows only when the wait is long, so nothing flashes and nothing jumps.
const shown = useDelayedBusy(true)
</script>

<template>
  <div
    data-slot="skeleton"
    :class="cn('bg-muted rounded-md animate-pulse', !shown && 'invisible', props.class)"
  />
</template>
