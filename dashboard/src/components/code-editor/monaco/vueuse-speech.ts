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

const SPEECH_REGION = /\/\/#region useSpeechS\w+\/[^]*?\/\/#endregion\n/;
const SPEECH_EXPORTS = / useSpeechS\w+,/gi;

/** A VueUse file without its browser speech function: bot speech is server audio only. */
export function withoutBrowserSpeech(source: string): string {
  return source.replace(SPEECH_REGION, '').replace(SPEECH_EXPORTS, '');
}
