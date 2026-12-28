<script setup lang="ts">
// One field of a form. error names what is wrong with its value; it shows under the field once the person left it
// or pressed Save (useTouched). A text or number box inside adds its own rule: required, or a range.
import type { HTMLAttributes } from 'vue'
import type { FieldVariants } from '.'
import { ref } from 'vue'
import { useTouchedField } from '@/composables/useTouched'
import { cn } from '@/lib/utils'
import { fieldVariants } from '.'
import FieldError from './FieldError.vue'

const props = withDefaults(defineProps<{
  class?: HTMLAttributes['class']
  orientation?: FieldVariants['orientation']
  error?: string
}>(), {
  orientation: 'vertical',
  error: undefined,
})

const root = ref<HTMLElement | null>(null)
const { shown, errorId, leave } = useTouchedField(root, () => props.error)
</script>

<template>
  <div
    ref="root"
    role="group"
    data-slot="field"
    :data-orientation="orientation"
    :class="cn(
      fieldVariants({ orientation }),
      props.class,
    )"
    @focusout="leave"
  >
    <slot />
    <FieldError v-if="shown !== undefined" :id="errorId" :problem="shown" />
  </div>
</template>
