<script setup lang="ts">
import type { SelectTriggerProps } from 'reka-ui'

import type { HTMLAttributes } from 'vue'
import { reactiveOmit } from '@vueuse/core'
import { SelectIcon, SelectTrigger, useForwardProps } from 'reka-ui'
import { useFieldControl } from '@/composables/useTouched'
import { cn } from '@/lib/utils'
import ChevronDown from '~icons/nnz/chevron-down'
import { selectTriggerClass } from './trigger-class'

const props = withDefaults(
  defineProps<SelectTriggerProps & { class?: HTMLAttributes['class'], size?: 'sm' | 'default' }>(),
  { size: 'default' },
)

const delegatedProps = reactiveOmit(props, 'class', 'size')
const forwardedProps = useForwardProps(delegatedProps)
const { invalid, describedBy } = useFieldControl()
</script>

<template>
  <SelectTrigger
    data-slot="select-trigger"
    :data-size="size"
    :aria-invalid="invalid"
    :aria-describedby="describedBy"
    v-bind="forwardedProps"
    :class="cn(selectTriggerClass, props.class)"
  >
    <slot />
    <SelectIcon as-child>
      <ChevronDown
        class="text-muted-foreground size-4 pointer-events-none transition-transform group-data-[state=open]:rotate-180"
        aria-hidden="true"
      />
    </SelectIcon>
  </SelectTrigger>
</template>
