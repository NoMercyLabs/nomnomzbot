<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { cn } from '@/lib/utils'
import { Input } from '@/components/ui/input'

const props = defineProps<{
  class?: HTMLAttributes['class']
}>()
</script>

<template>
  <Input
    data-slot="input-group-control"
    :class="cn(
      // The group dims as one box when its field is off, so the field does not dim a second time.
      'rounded-none border-0 bg-transparent shadow-none flex-1 disabled:opacity-100',
      props.class,
    )"
  />
</template>
