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
// (pipeline, visual editor) are desktop tools; the rest wait for page work (phone-sweep findings, 2026-12-22).
const bothPointers: readonly string[] = [
  'a-wider dashboard-pipeline',
  'a-wider dashboard-visual-editor',
  'b-tall-header dashboard-catalog',
  'b-tall-header dashboard-home',
  'b-tall-header dashboard-obs',
  'b-tall-header dashboard-overlays',
  'b-tall-header dashboard-pipeline',
];

// A mouse also shows the chat's dock and pop-out buttons, which push its controls onto a second row.
const fineOnly = ['b-tall-header dashboard-chat', 'b-tall-header dashboard-viewer-chat'];

// A control cut off or overlapping another (rule e): only the two editors, desktop tools, still break it.
const cutControls = ['e-cut-control dashboard-pipeline', 'e-cut-control dashboard-visual-editor'];

export const stillOpen = {
  fine: bothPointers.concat(fineOnly, cutControls),
  coarse: bothPointers.concat(cutControls),
} as const satisfies Record<'fine' | 'coarse', readonly string[]>;
