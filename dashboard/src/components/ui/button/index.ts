import type { VariantProps } from 'class-variance-authority'
import { cva } from 'class-variance-authority'

export { default as Button } from './Button.vue'

// One faint off look for the buttons with a fill or an edge: the color of the action is gone, so an off lead
// button never looks like the thing to press. A busy button keeps its color.
const offLook = 'disabled:not-aria-busy:border-(--kit-quiet-edge) disabled:not-aria-busy:bg-(--kit-quiet-bg) disabled:not-aria-busy:bg-none disabled:not-aria-busy:text-(--kit-quiet-text)'

export const buttonVariants = cva(
  'rounded-md border border-transparent bg-clip-padding font-(family-name:--kit-font-button) [word-spacing:0.14em] text-sm font-medium active:not-aria-[haspopup]:translate-y-px [&_svg:not([class*=size-])]:size-4 group/button inline-flex shrink-0 items-center justify-center whitespace-nowrap transition-all outline-none select-none cursor-pointer disabled:pointer-events-none disabled:cursor-not-allowed disabled:not-aria-busy:opacity-65 [&_svg]:pointer-events-none [&_svg]:shrink-0 aria-busy:[&>svg:not([data-slot=button-spinner])]:hidden',
  {
    variants: {
      variant: {
        default: 'rounded-full border-black/20 bg-linear-to-b from-(--kit-pill-from) to-(--kit-pill-to) font-extrabold text-(--kit-ink) hover:opacity-90 active:from-(--kit-pill-pressed) active:to-(--kit-pill-from)',
        outline: 'rounded-[12px] border-(--kit-quiet-edge) bg-(--kit-quiet-bg) font-semibold text-(--kit-quiet-text) hover:bg-(--kit-quiet-bg-hover) hover:text-(--kit-quiet-text-hover) active:bg-(--kit-quiet-bg-pressed) aria-expanded:bg-(--kit-quiet-bg-hover) aria-expanded:text-(--kit-quiet-text-hover)',
        secondary: 'rounded-full border-black/20 bg-(--kit-surface) font-semibold text-(--kit-lilac) hover:bg-(--kit-surface-hover) active:border-(--kit-surface) active:bg-(--kit-surface-pressed) aria-expanded:bg-(--kit-surface-hover)',
        ghost: 'text-foreground underline underline-offset-4 hover:bg-muted hover:text-foreground dark:hover:bg-muted/50 aria-expanded:bg-muted aria-expanded:text-foreground',
        destructive: 'rounded-full border-black/20 bg-(--kit-danger) font-extrabold text-(--kit-lilac) hover:bg-(--kit-danger-hover) active:bg-(--kit-danger-pressed)',
        link: 'text-primary underline underline-offset-4',
        // Something waits for this person (the notices button in the header): the one filled amber control.
        attention: 'rounded-full bg-clip-border bg-warning font-extrabold text-warning-foreground hover:bg-warning/90 active:bg-warning/80',
      },
      size: {
        'default': 'h-9 gap-1.5 px-2.5 has-data-[icon=inline-end]:pr-2 has-data-[icon=inline-start]:pl-2',
        'xs': 'h-6 gap-1 px-2 text-xs has-data-[icon=inline-end]:pr-1.5 has-data-[icon=inline-start]:pl-1.5 [&_svg:not([class*=size-])]:size-3',
        'sm': 'h-9 md:h-8 gap-1 px-2.5 has-data-[icon=inline-end]:pr-1.5 has-data-[icon=inline-start]:pl-1.5',
        'lg': 'h-10 gap-1.5 px-2.5 has-data-[icon=inline-end]:pr-2 has-data-[icon=inline-start]:pl-2',
        'icon': 'size-9',
        'icon-xs': 'size-6 [&_svg:not([class*=size-])]:size-3',
        'icon-sm': 'size-9 md:size-8',
        'icon-lg': 'size-10',
      },
    },
    compoundVariants: [
      { variant: ['default', 'outline', 'secondary', 'destructive', 'attention'], class: offLook },
      // In a gray row the fill is the row's own gray, so a text button needs an edge to read as a button.
      { variant: 'outline', size: ['default', 'xs', 'sm', 'lg'], class: 'border-input' },
      // An icon-only ghost has no text to underline, so it gets the outline edge instead.
      { variant: 'ghost', size: ['icon', 'icon-xs', 'icon-sm', 'icon-lg'], class: 'border-input no-underline' },
    ],
    defaultVariants: {
      variant: 'default',
      size: 'default',
    },
  },
)
export type ButtonVariants = VariantProps<typeof buttonVariants>
