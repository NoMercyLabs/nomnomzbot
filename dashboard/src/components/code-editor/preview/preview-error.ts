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

// What the error overlay over the preview shows (server preview.js showBuildError and showRuntimeError).
import type { BuildFailure } from 'esbuild-wasm/esm/browser.js';
import type { FileLine } from './stack-location';
import { VFS_PREFIX } from './stack-location';

export type PreviewErrorKind = 'build' | 'run';

export type PreviewError = {
  kind: PreviewErrorKind;
  message: string;
  where: FileLine | null;
  details: string;
};

function isBuildFailure(error: Error): error is BuildFailure {
  return 'errors' in error && Array.isArray(error.errors);
}

/** A failed build: esbuild's first message, with its file and line when it has them. */
export function buildError(error: Error) {
  const first = isBuildFailure(error)
    ? error.errors[0]
    : undefined;
  const file = first?.location?.file.replace(VFS_PREFIX, '');
  const line = first?.location?.line;

  return {
    kind: 'build',
    message: first?.text ?? error.message,
    where: file && line
      ? { file, line }
      : null,
    details: error.message,
  } as const satisfies PreviewError;
}

export function runError(message: string, stack: string, where: FileLine | null) {
  return {
    kind: 'run',
    message,
    where,
    details: stack,
  } as const satisfies PreviewError;
}
