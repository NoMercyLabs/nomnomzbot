<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { useVModel } from '@vueuse/core'
import { useFieldControl } from '@/composables/useTouched'
import { cn } from '@/lib/utils'

const props = defineProps<{
  class?: HTMLAttributes['class']
  defaultValue?: string | number
  modelValue?: string | number
  // An empty box is wrong: the Field around it says so once the person leaves it.
  required?: boolean
}>()

const emits = defineEmits<{
  (e: 'update:modelValue', payload: string | number): void
}>()

const modelValue = useVModel(props, 'modelValue', emits, {
  passive: true,
  defaultValue: props.defaultValue,
})

const { invalid, describedBy } = useFieldControl(() =>
  props.required && String(modelValue.value ?? '').trim() === ''
    ? { key: 'common.wrong.required' }
    : undefined)
</script>

<template>
  <textarea
    v-model="modelValue"
    data-slot="textarea"
    :aria-required="required || undefined"
    :aria-invalid="invalid"
    :aria-describedby="describedBy"
    :class="cn('border-input bg-background rounded-md border px-2.5 py-2 text-base shadow-xs transition-[color,box-shadow] md:text-sm flex field-sizing-content min-h-16 w-full outline-none placeholder:text-muted-foreground disabled:cursor-not-allowed disabled:opacity-50', props.class)"
  />
</template>
