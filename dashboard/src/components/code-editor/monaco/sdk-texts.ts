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

// Finds the texts in the code that go to the bot: the settings of an action and the text of template.render. It runs
// in the language worker, which has the TypeScript parser.
import ts from 'typescript';

/** One text the code hands to the bot. `start` and `end` are the offsets between its quotes. */
export type SdkText = {
  start: number;
  end: number;
  /** The action it goes to; null for template.render. The editor checks that the action exists. */
  action: string | null;
  /** The action setting that holds it; null for template.render and for a text deeper inside a setting. */
  field: string | null;
  /** The action's other settings that are plain texts: a scene narrows the list of its sources. */
  settings: Record<string, string>;
  /** The names the call fills in itself; null when they are not written out in the call. */
  names: string[] | null;
  /** False for a piece of a `text ${with} code`. */
  whole: boolean;
};

/** What the language worker adds for the page: the texts of one file, by its address. */
export type SdkTextReader = { getSdkTexts: (uri: string) => SdkText[] };

type Place = Pick<SdkText, 'action' | 'settings' | 'names'>;

const SCRIPT_BLOCK = /(<script\b[^>]*>)([\s\S]*?)<\/script>/gi;

// The scripts of a Vue file with every other character blanked, so an offset is the same in both.
function scriptsOf(vue: string): string {
  let code = '';

  for (const block of vue.matchAll(SCRIPT_BLOCK)) {
    const start = block.index + (block[1] ?? '').length;

    code += vue.slice(code.length, start).replaceAll(/[^\n]/g, ' ');
    code += block[2] ?? '';
  }

  return code;
}

function nameOf(property: ts.ObjectLiteralElementLike): string | null {
  return property.name && (ts.isIdentifier(property.name) || ts.isStringLiteralLike(property.name))
    ? property.name.text
    : null;
}

function plainTexts(params: ts.ObjectLiteralExpression): Record<string, string> {
  const texts: Record<string, string> = {};

  for (const property of params.properties) {
    const name = nameOf(property);

    if (name === null || !ts.isPropertyAssignment(property)) continue;

    if (ts.isStringLiteralLike(property.initializer)) {
      texts[name] = property.initializer.text;
    }
  }

  return texts;
}

function filledNames(values: ts.Expression | undefined): string[] | null {
  if (values === undefined)
    return [];

  if (!ts.isObjectLiteralExpression(values))
    return null;

  const names = values.properties.map(nameOf);

  return names.every((name) => name !== null)
    ? names
    : null;
}

// The quotes, backticks, ${ and } around a piece of text are one or two characters wide.
function pieceOf(node: ts.LiteralLikeNode, source: ts.SourceFile) {
  const closing = ts.isTemplateHead(node) || ts.isTemplateMiddle(node)
    ? 2
    : 1;

  return {
    start: node.getStart(source) + 1,
    end: node.getEnd() - closing,
  } as const satisfies Pick<SdkText, 'start' | 'end'>;
}

function piecesOf(node: ts.Node): ts.LiteralLikeNode[] {
  if (ts.isStringLiteralLike(node))
    return [node];

  return ts.isTemplateExpression(node)
    ? [node.head, ...node.templateSpans.map((span) => span.literal)]
    : [];
}

/** Every text of `code` that goes to the bot, in written order. */
export function sdkTextsOf(code: string, isVue: boolean): SdkText[] {
  const source = ts.createSourceFile(
    'code.ts',
    isVue
      ? scriptsOf(code)
      : code,
    ts.ScriptTarget.Latest,
    true,
  );
  const texts: SdkText[] = [];

  function add(node: ts.Node, place: Place, field: string | null): void {
    const pieces = piecesOf(node);

    for (const piece of pieces) {
      texts.push({
        ...place,
        ...pieceOf(piece, source),
        field,
        whole: pieces.length === 1,
      });
    }
  }

  // A setting is a text, a list of texts, or holds texts deeper inside.
  function addSetting(value: ts.Node, place: Place, field: string | null): void {
    if (piecesOf(value).length > 0) {
      add(value, place, field);
    } else if (ts.isArrayLiteralExpression(value)) {
      value.elements.forEach((item) => addSetting(item, place, field));
    } else if (ts.isObjectLiteralExpression(value)) {
      value.properties
        .filter(ts.isPropertyAssignment)
        .forEach((property) => addSetting(property.initializer, place, null));
    }
  }

  function readCall({ expression, arguments: [first, second, third] }: ts.CallExpression): void {
    if (first && ts.isPropertyAccessExpression(expression) && expression.name.text === 'render') {
      add(first, {
        action: null,
        settings: {},
        names: filledNames(second),
      }, null);

      return;
    }

    // A widget often wraps actions.invoke in a function of its own, so the shape of the call counts, not its name.
    if (!first || !ts.isStringLiteralLike(first)) return;

    if (!second || !ts.isObjectLiteralExpression(second)) return;

    const place = {
      action: first.text,
      settings: plainTexts(second),
      names: filledNames(third),
    } as const satisfies Place;

    second.properties
      .filter(ts.isPropertyAssignment)
      .forEach((property) => addSetting(property.initializer, place, nameOf(property)));
  }

  function visit(node: ts.Node): void {
    if (ts.isCallExpression(node)) {
      readCall(node);
    }

    ts.forEachChild(node, visit);
  }

  visit(source);

  return texts;
}
