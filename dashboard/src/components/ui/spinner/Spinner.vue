<script setup lang="ts">
import type { HTMLAttributes } from 'vue'

import { Loader2Icon } from '@lucide/vue'
import { cn } from '@/lib/utils'

// Beside words that say what is busy, the spinner says nothing itself. Standing alone, it needs a label.
const props = defineProps<{
  class?: HTMLAttributes['class']
  label?: string
}>()
</script>

<template>
  <Loader2Icon
    :role="props.label ? 'status' : undefined"
    :aria-label="props.label"
    :aria-hidden="props.label ? undefined : 'true'"
    :class="cn('size-4 animate-spin', props.class)"
  />
</template>
