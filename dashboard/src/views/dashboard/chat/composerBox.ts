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
    'border-input bg-background aria-invalid:border-destructive',
    'aria-invalid:inset-ring aria-invalid:inset-ring-destructive',
    // The focus line and error edge of every control (styles/frame.css).
    'outline-offset-2 outline-ring focus-visible:outline-2',
    // Four whole lines at most: 4 x 28px, the padding and the border.
    'max-h-30 min-h-9 w-full min-w-0 overflow-y-auto rounded-md border',
    'py-0.75 ps-2.5 pe-2.5 text-base leading-7 break-words whitespace-pre-wrap',
    'shadow-xs transition-[color,box-shadow] md:text-sm',
  ].join(' '),
  placeholder: 'inset-s-[calc(--spacing(2.5)+1px)] text-base md:text-sm',
  // The hint line starts where the typed text starts.
  hint: 'px-[calc(--spacing(2.5)+1px)]',
} as const satisfies Record<string, string>;

const onTouch = {
  field: [
    'flex min-w-0 basis-full items-end gap-1 rounded-[calc(var(--hit)/2+5px)] border border-input p-1',
    'bg-background shadow-xs transition-[color,box-shadow] has-[[aria-invalid=true]]:border-destructive',
    'has-[[aria-invalid=true]]:inset-ring has-[[aria-invalid=true]]:inset-ring-destructive',
    // No gap: the open emote tray lies 3px above the field.
    'outline-ring has-[[data-composer]:focus-visible]:outline-2',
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
