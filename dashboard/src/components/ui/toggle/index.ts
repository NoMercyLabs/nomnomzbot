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
        // A switch with a channel-wide effect (Shield mode): a quiet button with a green icon when off, since off
        // asks nothing of anyone, and the destructive fill of the chat alarm when on (lilac on kit-danger
        // measured 3.94:1, under AA).
        danger: 'rounded-[12px] border border-(--kit-quiet-edge) bg-(--kit-quiet-bg) font-semibold text-(--kit-quiet-text) [&_svg]:text-success hover:bg-(--kit-quiet-bg-hover) hover:text-(--kit-quiet-text-hover) aria-pressed:[&_svg]:text-current aria-pressed:border-destructive aria-pressed:bg-destructive aria-pressed:text-destructive-foreground aria-pressed:hover:bg-destructive aria-pressed:hover:text-destructive-foreground focus-visible:ring-2 focus-visible:ring-success/40 aria-pressed:focus-visible:ring-destructive/40',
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
