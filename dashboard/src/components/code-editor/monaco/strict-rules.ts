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

import * as monaco from 'monaco-editor/editor/editor.api.js';
import { smallEdits } from './small-edits';
import StrictWorker from './strict-lint.worker?worker';

/** The marker owner of the strict rules, apart from the type checks. */
export const STRICT_RULES_OWNER = 'nnz-strict';

const LANGUAGES = new Set<string>(['vue', 'typescript', 'javascript']);
const FIX_FILE_COMMAND = `${STRICT_RULES_OWNER}.fixFile`;
const DEBOUNCE_MS = 400;

export type StrictWarning = {
  rule: string;
  message: string;
  line: number;
  column: number;
  endLine: number;
  endColumn: number;
  /** The automatic fix, as places in the text; missing when a person must decide. */
  fix?: {
    start: number;
    end: number;
    text: string;
  };
};

export type StrictLintWorker = {
  warningsOf: (uri: string) => Promise<StrictWarning[]>;
  fixedText: (uri: string) => Promise<string | undefined>;
};

export type StrictRuleWords = {
  fixOne: (rule: string) => string;
  fixFile: () => string;
};

type Model = monaco.editor.ITextModel;

function toMarker(warning: StrictWarning) {
  return {
    severity: monaco.MarkerSeverity.Warning,
    message: warning.message,
    code: warning.rule,
    startLineNumber: warning.line,
    startColumn: warning.column,
    endLineNumber: warning.endLine,
    endColumn: warning.endColumn,
  } as const satisfies monaco.editor.IMarkerData;
}

function editOf(model: Model, fix: NonNullable<StrictWarning['fix']>) {
  const start = model.getPositionAt(fix.start);
  const end = model.getPositionAt(fix.end);

  return { range: monaco.Range.fromPositions(start, end), text: fix.text } as const;
}

/**
 * Holds the project's files to the strict rules: a warning per broken rule, with a fix for that place and one for
 * the whole file. A warning never stops a save. `files` are the project's own models, not the SDK's types;
 * `onFixable` hears how many warnings have an automatic fix.
 */
export function startStrictRules(
  files: () => readonly Model[],
  words: StrictRuleWords,
  onFixable: (count: number) => void,
) {
  const worker = monaco.editor.createWebWorker<StrictLintWorker>({ worker: new StrictWorker() });
  const found = new Map<Model, { version: number; warnings: readonly StrictWarning[] }>();
  const checked = new Map<Model, number>();
  let disposed = false;
  let timer: ReturnType<typeof setTimeout> | undefined;

  async function check(model: Model): Promise<void> {
    const version = model.getVersionId();

    if (checked.get(model) === version) return;

    checked.set(model, version);

    const service = await worker.withSyncedResources([model.uri]);
    const warnings = await service.warningsOf(model.uri.toString());

    if (disposed || model.isDisposed() || model.getVersionId() !== version) return;

    found.set(model, { version, warnings });
    monaco.editor.setModelMarkers(model, STRICT_RULES_OWNER, warnings.map(toMarker));
  }

  function codeFiles(): Model[] {
    return files().filter((model) => LANGUAGES.has(model.getLanguageId()));
  }

  async function checkAll(): Promise<void> {
    const models = codeFiles();

    await Promise.all(models.map(check));

    if (disposed) return;

    const warnings = models.flatMap((model) => found.get(model)?.warnings ?? []);

    onFixable(warnings.filter((warning) => warning.fix).length);
  }

  function schedule(): void {
    clearTimeout(timer);
    timer = setTimeout(() => void checkAll(), DEBOUNCE_MS);
  }

  async function fixesOf(model: Model): Promise<ReturnType<typeof smallEdits>> {
    const version = model.getVersionId();
    const service = await worker.withSyncedResources([model.uri]);
    const text = await service.fixedText(model.uri.toString());

    // Typing went on while the fix was made: the newer text wins.
    if (disposed || model.isDisposed() || model.getVersionId() !== version)
      return [];

    return text === undefined
      ? []
      : smallEdits(model.getValue(), text);
  }

  /** Applies every automatic fix in one step, so one undo takes it back. */
  async function fixFile(model: Model): Promise<void> {
    const edits = await fixesOf(model);

    if (edits.length === 0) return;

    model.pushStackElement();
    model.pushEditOperations([], edits, () => null);
    model.pushStackElement();
  }

  async function fixAll(): Promise<void> {
    await Promise.all(codeFiles().map(fixFile));
  }

  const command = monaco.editor.registerCommand(FIX_FILE_COMMAND, (_accessor, uri: monaco.Uri) => {
    const model = monaco.editor.getModel(uri);

    if (model) {
      void fixFile(model);
    }
  });

  function actionsAt(model: Model, range: monaco.Range): monaco.languages.CodeAction[] {
    const current = found.get(model);

    if (current?.version !== model.getVersionId())
      return [];

    const here = current.warnings.filter((warning) => {
      const marker = toMarker(warning);

      return monaco.Range.areIntersectingOrTouching(range, marker);
    });

    const actions: monaco.languages.CodeAction[] = [];

    for (const warning of here) {
      if (!warning.fix) continue;

      const textEdit = editOf(model, warning.fix);

      actions.push({
        title: words.fixOne(warning.rule),
        kind: 'quickfix',
        diagnostics: [toMarker(warning)],
        edit: { edits: [{
          resource: model.uri,
          textEdit,
          versionId: current.version,
        }] },
      });
    }

    if (here.length > 0 && current.warnings.some((warning) => warning.fix)) {
      const title = words.fixFile();

      actions.push({
        title,
        kind: 'quickfix',
        diagnostics: here.map(toMarker),
        command: {
          id: FIX_FILE_COMMAND,
          title,
          arguments: [model.uri],
        },
      });
    }

    return actions;
  }

  const actions = monaco.languages.registerCodeActionProvider([...LANGUAGES], {
    provideCodeActions: (model, range) => ({
      actions: actionsAt(model, range),
      dispose: () => undefined,
    }),
  });

  // Format Document gives the same layout as a save.
  const formatter = monaco.languages.registerDocumentFormattingEditProvider([...LANGUAGES], {
    provideDocumentFormattingEdits: async (model) => {
      const edits = await fixesOf(model);

      return edits.map(({ range, text }) => ({ range, text: text ?? '' }));
    },
  });

  void checkAll();

  return {
    schedule,
    fixAll,
    dispose() {
      disposed = true;
      clearTimeout(timer);
      actions.dispose();
      formatter.dispose();
      command.dispose();
      worker.dispose();

      for (const model of checked.keys()) {
        if (!model.isDisposed()) {
          monaco.editor.setModelMarkers(model, STRICT_RULES_OWNER, []);
        }
      }
    },
  } as const;
}

export type StrictRules = ReturnType<typeof startStrictRules>;
