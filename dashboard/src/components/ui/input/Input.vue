<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { useVModel } from '@vueuse/core'
import { useFieldControl } from '@/composables/useTouched'
import { cn } from '@/lib/utils'

const props = defineProps<{
  defaultValue?: string | number
  modelValue?: string | number
  // An empty box is wrong: the Field around it says so once the person leaves it.
  required?: boolean
  class?: HTMLAttributes['class']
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
  <input
    v-model="modelValue"
    data-slot="input"
    :aria-required="required || undefined"
    :aria-invalid="invalid"
    :aria-describedby="describedBy"
    :class="cn(
      'border-input bg-background h-9 rounded-md border px-2.5 py-1 text-base shadow-xs transition-[color,box-shadow] file:h-7 file:text-sm file:font-medium md:text-sm w-full min-w-0 outline-none file:inline-flex file:border-0 file:bg-transparent file:text-foreground placeholder:text-muted-foreground disabled:pointer-events-none disabled:cursor-not-allowed disabled:opacity-50',
      props.class,
    )"
  >
</template>
