<script setup lang="ts">
import type { PopoverAnchorProps } from 'reka-ui'
import { PopoverAnchor } from 'reka-ui'

const props = defineProps<PopoverAnchorProps>()
</script>

<template>
  <!-- No data-slot of its own: with as-child it would replace the field's slot, and the field would lose its look. -->
  <PopoverAnchor v-bind="props">
    <slot />
  </PopoverAnchor>
</template>
