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

// Emmet: `template` or `ul>li*3` and Tab writes the tags, `m10` writes `margin: 10px;`. Volar's own Emmet needs a
// Node module that a browser lacks, so it never answers.
import { htmlData } from '@vscode/emmet-helper/lib/esm/data.js';
import expand, { extract } from 'emmet';
import * as monaco from 'monaco-editor/editor/editor.api.js';

const LANGUAGES = ['vue', 'html', 'css'] as const;
const TRIGGERS = '>+^*()#.[]$@-{}!:0123456789';
const TAGS: ReadonlySet<string> = new Set(htmlData.tags);

const CODE_BLOCK = /<(script|style)\b[^>]*>(?:(?!<\/\1)[^])*(?:<\/\1\s*>|$)/g;
const OPEN_BLOCK = /<(script|style)\b[^>]*>(?:(?!<\/\1)[^])*$/;
// Everything of a page that is not plain text: comments, {{ }} and tags, the last one maybe not closed yet.
const NOT_TEXT = /<!--[^]*?(?:-->|$)|\{\{[^]*?(?:\}\}|$)|<\/?[a-z](?:"[^"]*(?:"|$)|'[^']*(?:'|$)|[^"'>])*(?:>|$)/gi;
const STYLE_COMMENT = /\/\*[^]*?(?:\*\/|$)/g;

export type EmmetPlace = 'markup' | 'stylesheet' | undefined;

function isInRule(style: string): boolean {
  const code = style.replace(STYLE_COMMENT, (comment) =>
    comment.endsWith('*/')
      ? ''
      : '}');

  return code.split('{').length > code.split('}').length;
}

function isInText(markup: string): boolean {
  const last = [...markup.matchAll(NOT_TEXT)].at(-1);

  if (last?.index === undefined || last.index + last[0].length < markup.length)
    return true;

  return /(?:-->|\}\}|>)$/.test(last[0]);
}

/** What Emmet may write at the end of this text: tags, styles, or nothing (in code, in a tag, in a comment). */
export function emmetPlaceAfter(before: string, language: string): EmmetPlace {
  const block = OPEN_BLOCK.exec(before);

  if (language === 'css' || block?.[1] === 'style') {
    const style = block
      ? before.slice(before.indexOf('>', block.index) + 1)
      : before;

    return isInRule(style)
      ? 'stylesheet'
      : undefined;
  }

  return !block && isInText(before.replace(CODE_BLOCK, ''))
    ? 'markup'
    : undefined;
}

function snippetField(index: number, placeholder: string): string {
  return placeholder
    ? `\${${index}:${placeholder}}`
    : `\${${index}}`;
}

/** The text of an abbreviation with its tab stops, or undefined when it is only a word. */
export function expandedAbbreviation(
  abbreviation: string,
  type: NonNullable<EmmetPlace>,
): string | undefined {
  // A word in a text is a word, unless it names a tag.
  if (type === 'markup' && /^\w+$/.test(abbreviation) && !TAGS.has(abbreviation.toLowerCase()))
    return undefined;

  try {
    const text = expand(abbreviation, {
      type,
      options: { 'output.indent': '  ', 'output.field': snippetField },
    });

    // Emmet did not know the style and only put a colon after it.
    return text === '' || (type === 'stylesheet' && text.startsWith(`${abbreviation}:`))
      ? undefined
      : text;
  } catch {
    // Half an abbreviation, such as `ul>(li`.
    return undefined;
  }
}

function suggestionsAt(
  model: monaco.editor.ITextModel,
  position: monaco.Position,
): monaco.languages.CompletionItem[] {
  const before = model.getValueInRange({
    startLineNumber: 1,
    startColumn: 1,
    endLineNumber: position.lineNumber,
    endColumn: position.column,
  });
  const type = emmetPlaceAfter(before, model.getLanguageId());

  if (!type)
    return [];

  const line = before.slice(before.lastIndexOf('\n') + 1);
  const found = extract(line, line.length, { type, lookAhead: false });

  if (!found)
    return [];

  // A style abbreviation is a whole declaration, not the value of one.
  if (type === 'stylesheet' && !/(?:^|[{;])\s*$/.test(line.slice(0, found.start)))
    return [];

  const text = expandedAbbreviation(found.abbreviation, type);

  if (text === undefined)
    return [];

  return [{
    label: found.abbreviation,
    kind: monaco.languages.CompletionItemKind.Snippet,
    detail: 'Emmet',
    documentation: text.replaceAll(/\$\{\d+(?::([^}]*))?\}/g, '$1'),
    insertText: text,
    insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet,
    filterText: found.abbreviation,
    sortText: '~',
    range: {
      startLineNumber: position.lineNumber,
      startColumn: found.start + 1,
      endLineNumber: position.lineNumber,
      endColumn: position.column,
    },
  }];
}

export function registerEmmet(): monaco.IDisposable {
  return monaco.languages.registerCompletionItemProvider([...LANGUAGES], {
    triggerCharacters: [...TRIGGERS],
    // Incomplete: every next letter makes another abbreviation.
    provideCompletionItems: (model, position) => ({
      suggestions: suggestionsAt(model, position),
      incomplete: true,
    }),
  });
}
