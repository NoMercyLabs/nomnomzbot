<script setup lang="ts">
import type { DropdownMenuContentEmits, DropdownMenuContentProps } from 'reka-ui'
import type { HTMLAttributes } from 'vue'
import { reactiveOmit } from '@vueuse/core'
import {
  DropdownMenuContent,
  DropdownMenuPortal,
  injectDropdownMenuRootContext,
  useForwardPropsEmits,
} from 'reka-ui'
import { rememberOpener, returnFocusOnlyForKeyboard } from '@/lib/focusReturn'
import { cn } from '@/lib/utils'

defineOptions({
  inheritAttrs: false,
})

const props = withDefaults(
  defineProps<DropdownMenuContentProps & { class?: HTMLAttributes['class'] }>(),
  {
    align: 'start',
    sideOffset: 4,
  },
)
const emits = defineEmits<DropdownMenuContentEmits>()

const delegatedProps = reactiveOmit(props, 'class')

const forwarded = useForwardPropsEmits(delegatedProps, emits)

// A trigger inside a Tooltip gives its place to the tooltip instead of the menu, and the menu then opens off the
// screen. So the menu reads the place of its own trigger, at the moment it opens.
const root = injectDropdownMenuRootContext()
const trigger = {
  get contextElement() {
    return root.triggerElement.value
  },
  getBoundingClientRect: () =>
    root.triggerElement.value?.getBoundingClientRect() ?? new DOMRect(),
}
</script>

<template>
  <DropdownMenuPortal>
    <DropdownMenuContent
      data-slot="dropdown-menu-content"
      v-bind="{ ...$attrs, ...forwarded }"
      :reference="props.reference ?? trigger"
      @open-auto-focus="rememberOpener"
      @close-auto-focus="returnFocusOnlyForKeyboard"
      :class="cn('data-open:animate-in data-closed:animate-out data-closed:fade-out-0 data-open:fade-in-0 data-closed:zoom-out-95 data-open:zoom-in-95 data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2 ring-foreground/10 bg-popover text-popover-foreground min-w-[max(--spacing(48),max-content)] rounded-md p-1 shadow-md ring-1 duration-(--motion-pop) cn-menu-translucent z-50 max-h-(--reka-dropdown-menu-content-available-height) w-max origin-(--reka-dropdown-menu-content-transform-origin) overflow-x-hidden overflow-y-auto data-[state=closed]:overflow-hidden', props.class)"
    >
      <slot />
    </DropdownMenuContent>
  </DropdownMenuPortal>
</template>
