<script setup lang="ts">
import type { SwitchRootEmits, SwitchRootProps } from 'reka-ui'
import type { HTMLAttributes } from 'vue'
import { reactiveOmit } from '@vueuse/core'
import {
  SwitchRoot,
  SwitchThumb,
  useForwardProps,
} from 'reka-ui'
import { useSavedMark } from '@/composables/useSavedMark'
import { cn } from '@/lib/utils'

// A switch saves at once and shows Saved when the save worked. After a refused save it stands as before, because
// it shows the stored value. A value that waits for Save is a Checkbox.
defineOptions({ inheritAttrs: false })

const props = withDefaults(defineProps<SwitchRootProps & {
  class?: HTMLAttributes['class']
  size?: 'sm' | 'default'
}>(), {
  size: 'default',
})

const emits = defineEmits<SwitchRootEmits>()

const delegatedProps = reactiveOmit(props, 'class', 'size')

const forwarded = useForwardProps(delegatedProps)
const { shown: savedShown, run } = useSavedMark()

function press(value: boolean): void {
  run(() => emits('update:modelValue', value))
}
</script>

<template>
  <SwitchRoot
    v-slot="slotProps"
    data-slot="switch"
    :data-size="size"
    v-bind="{ ...$attrs, ...forwarded }"
    @update:model-value="press"
    :class="cn(
      'data-checked:bg-linear-to-b data-checked:from-(--kit-switch-on-from) data-checked:to-(--kit-switch-on-to) data-checked:border-(--kit-switch-on-edge) data-unchecked:border-(--kit-switch-off-edge) data-unchecked:bg-transparent shrink-0 rounded-full border border-transparent shadow-xs data-[size=default]:h-[18.4px] data-[size=default]:w-8 data-[size=sm]:h-3.5 data-[size=sm]:w-6 peer group/switch relative inline-flex items-center transition-all outline-none after:absolute after:-inset-x-3 after:-inset-y-2 pointer-coarse:after:-inset-y-3 data-disabled:cursor-not-allowed data-disabled:opacity-50',
      props.class,
    )"
  >
    <SwitchThumb
      data-slot="switch-thumb"
      class="rounded-full data-checked:bg-linear-to-b data-checked:from-(--kit-switch-knob-from) data-checked:to-(--kit-switch-knob-to) data-unchecked:bg-linear-to-b data-unchecked:from-(--kit-thumb-off-from) data-unchecked:to-(--kit-thumb-off-to) group-data-[size=default]/switch:size-4 group-data-[size=sm]/switch:size-3 group-data-[size=default]/switch:data-checked:translate-x-[calc(100%-2px)] group-data-[size=sm]/switch:data-checked:translate-x-[calc(100%-2px)] group-data-[size=default]/switch:data-unchecked:translate-x-0 group-data-[size=sm]/switch:data-unchecked:translate-x-0 pointer-events-none block ring-0 transition-transform"
    >
      <slot name="thumb" v-bind="slotProps" />
    </SwitchThumb>
    <!-- Under the switch and out of the flow, so no row moves when it comes and goes. -->
    <span
      v-if="savedShown"
      data-slot="switch-saved"
      aria-hidden="true"
      class="pointer-events-none absolute top-full right-0 text-xs leading-none whitespace-nowrap text-muted-foreground"
    >{{ $t('saveBar.saved') }}</span>
  </SwitchRoot>
  <span class="sr-only" role="status">{{ savedShown ? $t('saveBar.saved') : '' }}</span>
</template>
