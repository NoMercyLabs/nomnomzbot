<script setup lang="ts">
// disabledReason: the button is off and says why (a tooltip; text in view on a phone). It names what to do.
// loading: the button is busy; it shows the spinner in place of its icon and cannot be pressed again.
import type { PrimitiveProps } from 'reka-ui'
import type { HTMLAttributes } from 'vue'
import type { ButtonVariants } from '.'
import { Primitive } from 'reka-ui'
import { computed } from 'vue'
import { OffReason } from '@/components/ui/off-reason'
import { cn } from '@/lib/utils'
import { buttonVariants } from '.'
import ButtonContent from './ButtonContent'

interface Props extends PrimitiveProps {
  variant?: ButtonVariants['variant']
  size?: ButtonVariants['size']
  class?: HTMLAttributes['class']
  disabled?: boolean
  disabledReason?: string
  loading?: boolean
}

defineOptions({ inheritAttrs: false })

const props = withDefaults(defineProps<Props>(), {
  as: 'button',
})

// A busy button shows that it is busy; the reason waits until the work is done.
const reason = computed(() => props.loading || props.asChild ? undefined : props.disabledReason)

// Off is left out, not false: a link rendered as a button would carry disabled="false".
const bound = computed(() => ({
  'data-slot': 'button',
  'data-variant': props.variant,
  'data-size': props.size,
  'as': props.as,
  'asChild': props.asChild,
  'disabled': props.disabled || props.loading || props.disabledReason !== undefined || undefined,
  'aria-busy': props.loading || undefined,
  'class': cn(buttonVariants({ variant: props.variant, size: props.size }), props.class),
}))
</script>

<template>
  <OffReason v-if="reason !== undefined" :reason="reason">
    <Primitive v-bind="{ ...bound, ...$attrs }">
      <ButtonContent><slot /></ButtonContent>
    </Primitive>
  </OffReason>
  <Primitive v-else v-bind="{ ...bound, ...$attrs }">
    <slot v-if="asChild" />
    <ButtonContent v-else :loading="loading"><slot /></ButtonContent>
  </Primitive>
</template>
