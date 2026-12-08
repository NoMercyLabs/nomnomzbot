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

// A minimal source map reader (server preview-sourcemap.js): it maps a stack position in the bundle back to
// the file and line the author wrote. Only the v3 `mappings` string and one lookup.

export type RawSourceMap = {
  mappings: string;
  sources?: readonly string[];
};

export type SourcePosition = {
  source: string;
  /** 1-based, as an error stack reports it. */
  line: number;
  column: number;
};

export type SourceMap = {
  /** `line` is 1-based and `column` 0-based, as an error stack reports them. */
  lookup: (line: number, column: number) => SourcePosition | null;
  /** Only an entry at exactly this column counts. */
  lookupExact: (line: number, column: number) => SourcePosition | null;
};

type Segment = {
  column: number;
  source: number;
  line: number;
  sourceColumn: number;
};

const BASE64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';

function decodeSegment(text: string): number[] {
  const numbers: number[] = [];
  let value = 0;
  let shift = 0;

  for (const char of text) {
    const digit = BASE64.indexOf(char);

    value += (digit & 31) << shift;

    if (digit & 32) {
      shift += 5;
      continue;
    }

    numbers.push(value & 1
      ? -(value >> 1)
      : value >> 1);

    value = 0;
    shift = 0;
  }

  return numbers;
}

// Segments are delta-encoded, so the lines are walked in order. The generated column restarts on every line;
// the source index, source line and source column carry across lines.
function decodeLines(mappings: string): Segment[][] {
  const lines: Segment[][] = [];
  let source = 0;
  let line = 0;
  let sourceColumn = 0;

  for (const text of mappings.split(';')) {
    let column = 0;
    const segments: Segment[] = [];

    for (const raw of text.split(',')) {
      if (raw === '') continue;

      const [columnDelta = 0, sourceDelta, lineDelta, sourceColumnDelta] = decodeSegment(raw);

      column += columnDelta;

      // A one-field segment marks a generated column with no source.
      if (sourceDelta === undefined || lineDelta === undefined) continue;

      if (sourceColumnDelta === undefined) continue;

      source += sourceDelta;
      line += lineDelta;
      sourceColumn += sourceColumnDelta;

      segments.push({
        column,
        source,
        line,
        sourceColumn,
      });
    }

    lines.push(segments);
  }

  return lines;
}

export function createSourceMap(map: RawSourceMap | null | undefined): SourceMap | null {
  if (!map || typeof map.mappings !== 'string')
    return null;

  const lines = decodeLines(map.mappings);

  function positionOf(segment: Segment) {
    return {
      source: map?.sources?.[segment.source] ?? '',
      line: segment.line + 1,
      column: segment.sourceColumn,
    } as const satisfies SourcePosition;
  }

  function lookupExact(line: number, column: number): SourcePosition | null {
    const exact = lines[line - 1]?.find((segment) => segment.column === column);

    return exact
      ? positionOf(exact)
      : null;
  }

  function lookup(line: number, column: number): SourcePosition | null {
    const segments = lines[line - 1];
    let best = segments?.[0];

    if (!segments || !best)
      return null;

    for (const segment of segments) {
      if (segment.column > column) break;

      best = segment;
    }

    return positionOf(best);
  }

  return { lookup, lookupExact };
}
