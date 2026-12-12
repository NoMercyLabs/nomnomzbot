import type { VariantProps } from 'class-variance-authority'
import { cva } from 'class-variance-authority'

export { default as Toggle } from './Toggle.vue'

export const toggleVariants = cva(
  'hover:text-foreground aria-pressed:bg-muted focus-visible:border-ring focus-visible:ring-ring/50 aria-invalid:ring-destructive/20 dark:aria-invalid:ring-destructive/40 aria-invalid:border-destructive gap-1 rounded-md text-sm font-medium transition-[color,box-shadow] [&_svg:not([class*=size-])]:size-4 group/toggle hover:bg-muted inline-flex shrink-0 items-center justify-center whitespace-nowrap outline-none focus-visible:ring-3 disabled:pointer-events-none disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:shrink-0',
  {
    variants: {
      variant: {
        default: 'bg-transparent',
        outline: 'rounded-[12px] border border-(--kit-quiet-edge) bg-(--kit-quiet-bg) font-semibold text-(--kit-quiet-text) hover:bg-(--kit-quiet-bg-hover) hover:text-(--kit-quiet-text-hover) aria-pressed:bg-(--kit-quiet-bg-pressed) aria-pressed:text-(--kit-quiet-text-hover) focus-visible:ring-2 focus-visible:ring-(--kit-focus-soft)',
        // A switch with a channel-wide effect (Shield mode): green words and edge when off, a red fill when on.
        danger: 'rounded-[12px] border border-success bg-(--kit-surface) font-semibold text-success hover:bg-success/15 hover:text-success aria-pressed:border-(--kit-danger) aria-pressed:bg-(--kit-danger) aria-pressed:text-(--kit-lilac) aria-pressed:hover:bg-(--kit-danger) aria-pressed:hover:text-(--kit-lilac) focus-visible:ring-2 focus-visible:ring-success/40 aria-pressed:focus-visible:ring-(--kit-danger)/40',
      },
      size: {
        default: 'h-9 min-w-9 px-2.5 has-data-[icon=inline-end]:pr-2 has-data-[icon=inline-start]:pl-2',
        sm: 'h-8 min-w-8 px-2.5 has-data-[icon=inline-end]:pr-1.5 has-data-[icon=inline-start]:pl-1.5',
        lg: 'h-10 min-w-10 px-2.5 has-data-[icon=inline-end]:pr-2 has-data-[icon=inline-start]:pl-2',
      },
    },
    defaultVariants: {
      variant: 'default',
      size: 'default',
    },
  },
)

export type ToggleVariants = VariantProps<typeof toggleVariants>
