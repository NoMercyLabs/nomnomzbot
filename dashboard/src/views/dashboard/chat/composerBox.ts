// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// The message box's looks. With a mouse the text box is the bordered shadcn input; on a touch screen one rounded
// field holds the text and its buttons, its corner concentric with the round 44px Send (radius 22 + 4 + 1).
const withMouse = {
  field: 'flex min-w-0 flex-1 items-end gap-2',
  box: [
    'dark:bg-input/30 border-input focus-visible:border-ring focus-visible:ring-ring/50',
    'aria-invalid:ring-destructive/20 dark:aria-invalid:ring-destructive/40',
    'aria-invalid:border-destructive dark:aria-invalid:border-destructive/50 aria-invalid:ring-3',
    // Four whole lines at most: 4 x 28px, the padding and the border.
    'focus-visible:ring-3 max-h-30 min-h-9 w-full min-w-0 overflow-y-auto rounded-md border',
    'bg-transparent py-0.75 ps-2.5 pe-2.5 text-base leading-7 break-words whitespace-pre-wrap',
    'shadow-xs transition-[color,box-shadow] outline-none md:text-sm',
  ].join(' '),
  placeholder: 'inset-s-[calc(--spacing(2.5)+1px)] text-base md:text-sm',
  // The hint line starts where the typed text starts.
  hint: 'px-[calc(--spacing(2.5)+1px)]',
} as const satisfies Record<string, string>;

const onTouch = {
  field: [
    'flex min-w-0 basis-full items-end gap-1 rounded-[calc(var(--hit)/2+5px)] border border-input p-1',
    'dark:bg-input/30 shadow-xs transition-[color,box-shadow] focus-within:border-ring',
    'focus-within:ring-3 focus-within:ring-ring/50 has-[[aria-invalid=true]]:border-destructive',
    'has-[[aria-invalid=true]]:ring-destructive/20',
  ].join(' '),
  box: [
    // A border, not padding: it stays when long text is scrolled to its end.
    'max-h-32 min-h-11 w-full min-w-0 overflow-y-auto border-y-8 border-transparent bg-transparent ps-3',
    'pe-1 text-base',
    'leading-7 break-words whitespace-pre-wrap outline-none',
  ].join(' '),
  placeholder: 'inset-s-3 inset-e-0 text-base',
  hint: 'px-[calc(--spacing(4)+1px)]',
} as const satisfies Record<string, string>;

export function composerBox(touch: boolean) {
  return touch
    ? onTouch
    : withMouse;
}
