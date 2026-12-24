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

// The pages that still break a failing phone rule, as "<rule> <route name>". This list may only shrink: a fixed
// page fails the test until its line is removed, and a new break fails it until the page is fixed. The two editors
// (pipeline, visual editor) are desktop tools and stay open (phone-sweep findings, 2026-12-22).
const bothPointers: readonly string[] = [
  'a-wider dashboard-pipeline',
  'a-wider dashboard-visual-editor',
  'b-tall-header dashboard-pipeline',
];

// A control cut off or overlapping another (rule e): only the two editors, desktop tools, still break it.
const cutControls = ['e-cut-control dashboard-pipeline', 'e-cut-control dashboard-visual-editor'];

// The visual editor draws its scene beside its panels, so its text is covered and squeezed at 768 too.
const editorText = ['f-covered-text dashboard-visual-editor', 'g-squeezed-text dashboard-visual-editor'];
const phone = bothPointers.concat(cutControls, editorText);

export const stillOpen = {
  fine: phone,
  coarse: phone,
  narrow: phone,
  tablet: editorText,
} as const satisfies Record<'fine' | 'coarse' | 'narrow' | 'tablet', readonly string[]>;
