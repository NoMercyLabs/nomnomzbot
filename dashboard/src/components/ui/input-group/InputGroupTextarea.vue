<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { cn } from '@/lib/utils'
import { Textarea } from '@/components/ui/textarea'

const props = defineProps<{
  class?: HTMLAttributes['class']
}>()
</script>

<template>
  <Textarea
    data-slot="input-group-control"
    :class="cn(
      // The group dims as one box when its field is off, so the field does not dim a second time.
      'rounded-none border-0 bg-transparent py-2 shadow-none flex-1 resize-none disabled:opacity-100',
      props.class,
    )"
  />
</template>
