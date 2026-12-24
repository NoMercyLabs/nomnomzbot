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

import type { Component } from 'vue';

// A panel toggle of the chat toolbar, drawn as a button in the bar or as an item of its More menu.
export type ChatTool = 'player' | 'people' | 'modTools' | 'identity' | 'display';

export type ToolbarTool = {
  key: ChatTool;
  buttonMarker: string;
  menuMarker: string;
  label: string;
  icon: Component;
  open: boolean;
  operatorOnly: boolean;
  // Shown beside the icon at every width of the bar.
  count?: number;
};
