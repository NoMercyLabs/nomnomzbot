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

import { type MaybeComputedElementRef, useBreakpoints, useElementSize, useMediaQuery } from '@vueuse/core';
import { computed, type ComputedRef, type Ref } from 'vue';

// The one place the dashboard asks "is there room?". A view never writes a width into a media query or a size
// check of its own (structure.spec guards it): it names a width from this table and gets a ref back.
// Stoney 2026-10-18: "extract things like these into reusables".
export const widths = {
  // A chat feed keeps a free strip beside its text for the line buttons from here.
  lineTray: 576,
  // The frame shows an icon rail from here; below it, a bottom bar.
  rail: 600,
  // Below this width a screen is a phone width (a phone also has a coarse pointer, see usePhone).
  tablet: 768,
  // The frame shows the full sidebar from here; narrower, it would squeeze a list page to half (Stoney, 2026-12-09).
  sidebar: 1024,
  // A side panel folds in beside the rail, which is 176px narrower than the sidebar, from here.
  besideRail: 1080,
  // A side panel sits beside the content from here.
  wide: 1280,
  // A page keeps a pinned panel, its content and a 480px details panel side by side from here.
  threePanels: 1600,
  // Chat keeps two side panels open together from this window width.
  twoPanels: 1800,
} as const satisfies Record<string, number>;

export type LayoutWidth = keyof typeof widths;

// The window is at least this wide.
export function useScreenFrom(name: LayoutWidth): ComputedRef<boolean> {
  return useBreakpoints(widths).greaterOrEqual(name);
}

// The window is narrower than a tablet, a touch screen or not.
export function useNarrowScreen(): ComputedRef<boolean> {
  return useBreakpoints(widths).smaller('tablet');
}

// A screen worked with the finger: a phone or a tablet.
export function useTouchScreen(): Ref<boolean> {
  return useMediaQuery('(pointer: coarse)');
}

// A phone held sideways: a touch screen as wide as a small tablet with little height (the `flat:` variant). An open
// keyboard takes height too, so the width keeps an upright phone and a large tablet out while somebody types.
export function useFlatPhone(): Ref<boolean> {
  return useMediaQuery('(min-width: 560px) and (max-width: 1023px) and (max-height: 500px) and (pointer: coarse)');
}

// A phone, held upright or sideways: a touch screen that is narrow or flat. A narrow desktop window is not a phone.
export function usePhone(): ComputedRef<boolean> {
  const narrow = useNarrowScreen();
  const touch = useTouchScreen();
  const flat = useFlatPhone();

  return computed(() =>
    flat.value || (narrow.value && touch.value));
}

// The width of an element (not the window), for a box that shares the window with a sidebar or a drawer.
// Before the first measure it assumes the window width. A board counts its columns from this width and the
// minimums its panels declare (composables/useBoard.ts), not from a width in the table.
export function useWidth(target: MaybeComputedElementRef): Ref<number> {
  const { width } = useElementSize(target, { width: window.innerWidth, height: 0 });

  return width;
}

// The room inside an element, for content that is scaled to fit it (the editor's preview stage). Zero until the
// first measure.
export function useBoxSize(target: MaybeComputedElementRef) {
  const { width, height } = useElementSize(target);

  return { width, height } as const satisfies { width: Ref<number>; height: Ref<number> };
}

// The height an element takes on the page, its padding and border included. Zero until the first measure.
export function useOuterHeight(target: MaybeComputedElementRef): Ref<number> {
  const { height } = useElementSize(target, { width: 0, height: 0 }, { box: 'border-box' });

  return height;
}

// Whether an element is at least the named width.
export function useFits(
  target: MaybeComputedElementRef,
  name: LayoutWidth,
) {
  const width = useWidth(target);
  const fits = computed(() =>
    width.value >= widths[name]);

  return { width, fits } as const satisfies { width: Ref<number>; fits: ComputedRef<boolean> };
}
