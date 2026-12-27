import { defineComponent, Fragment, h, Text, type VNode } from 'vue'
import { Spinner } from '@/components/ui/spinner'

// Text nodes do not count in CSS :first-child/:last-child. Give labels an element so an
// icon beside a plain translated string gets the same geometry as one beside a span.
function labels(nodes: (VNode | string | number)[]): (VNode | string | number)[] {
  return nodes.map((node) => {
    if (typeof node === 'string' || typeof node === 'number') {
      return String(node).trim() ? h('span', String(node)) : node
    }
    if (node.type === Text && String(node.children).trim()) {
      return h('span', String(node.children))
    }
    if (node.type === Fragment && Array.isArray(node.children)) {
      return h(Fragment, labels(node.children as VNode[]))
    }
    return node
  })
}

// The button itself says it is busy (aria-busy), so the spinner stays out of the button's name.
function spinner(): VNode {
  return h(Spinner, { 'data-slot': 'button-spinner', 'aria-hidden': 'true' })
}

export default defineComponent({
  props: { loading: { type: Boolean, default: false } },
  setup(props, { slots }) {
    return () => {
      const content = labels(slots.default?.() ?? [])

      return props.loading
        ? [spinner(), ...content]
        : content
    }
  },
})
