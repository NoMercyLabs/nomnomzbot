import type { VariantProps } from 'class-variance-authority'
import { cva } from 'class-variance-authority'

export { default as ClampedText } from './ClampedText.vue'
export { default as Table } from './Table.vue'
export { default as TableBody } from './TableBody.vue'
export { default as TableCaption } from './TableCaption.vue'
export { default as TableCell } from './TableCell.vue'
export { default as TableEmpty } from './TableEmpty.vue'
export { default as TableFooter } from './TableFooter.vue'
export { default as TableHead } from './TableHead.vue'
export { default as TableHeader } from './TableHeader.vue'
export { default as TableRow } from './TableRow.vue'

// `text` is free text (a name, a message, a reason): the cell clamps it, so no row stretches.
export const tableCellVariants = cva(
  'px-2 py-(--row-pad-y) align-middle [&:has([role=checkbox])]:pr-0',
  {
    variants: {
      variant: {
        default: 'whitespace-nowrap',
        text: 'whitespace-normal',
      },
    },
    defaultVariants: {
      variant: 'default',
    },
  },
)
export type TableCellVariants = VariantProps<typeof tableCellVariants>
