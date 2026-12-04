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
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { effectScope } from 'vue';
import { useWorkspaceModels, type WorkspaceModels } from '../useWorkspaceModels';

const FILES = {
  'index.vue': '<template><p>hi</p></template>\n',
  'lib/helper.ts': 'export const two: number = 2;\n',
  'components/Badge.vue': '<template><b /></template>\n',
} as const satisfies Record<string, string>;

const scopes: ReturnType<typeof effectScope>[] = [];

function open(files: Record<string, string>, onEdit = (): void => undefined): WorkspaceModels {
  const scope = effectScope();

  scopes.push(scope);

  return scope.run(() => useWorkspaceModels(monaco, files, onEdit))!;
}

function uris(): string[] {
  return monaco.editor.getModels().map((model) => model.uri.toString());
}

// registerVueLanguage registers these before the workspace makes its models; a model made before gets plaintext.
beforeAll(() => {
  monaco.languages.register({ id: 'vue', extensions: ['.vue'] });
  monaco.languages.register({ id: 'typescript', extensions: ['.ts'] });
});

afterEach(() => {
  scopes.splice(0).forEach((scope) => scope.stop());
});

describe('useWorkspaceModels', () => {
  it('makes one model per file, at its file URI, with its text and language', () => {
    const models = open(FILES);

    expect(models.paths.value).toEqual(['components/Badge.vue', 'index.vue', 'lib/helper.ts']);

    const helper = models.modelOf('lib/helper.ts');

    expect(helper?.uri.toString()).toBe('file:///lib/helper.ts');
    expect(helper?.getValue()).toBe(FILES['lib/helper.ts']);
    expect(helper?.getLanguageId()).toBe('typescript');
    expect(models.pathOf(monaco.Uri.parse('file:///components/Badge.vue'))).toBe('components/Badge.vue');
  });

  it('puts an edit made in a model into the files that Save sends', () => {
    const models = open(FILES);
    const index = models.modelOf('index.vue');

    index?.setValue('<template><p>edited</p></template>\n');

    expect(models.snapshot()).toEqual({
      ...FILES,
      'index.vue': '<template><p>edited</p></template>\n',
    });
  });

  it('adds an empty file at a cleaned path, in the list, in Save and in Monaco', () => {
    let edits = 0;
    const models = open(FILES, () =>
      edits++);

    expect(models.create('/lib//util.ts ')).toBe('lib/util.ts');

    expect(models.paths.value).toEqual(['components/Badge.vue', 'index.vue', 'lib/helper.ts', 'lib/util.ts']);
    expect(models.snapshot()['lib/util.ts']).toBe('');
    expect(models.modelOf('lib/util.ts')?.getLanguageId()).toBe('typescript');
    expect(uris()).toContain('file:///lib/util.ts');
    expect(edits).toBe(1);
  });

  it('refuses a new file whose path is taken or empty, and changes nothing', () => {
    const models = open(FILES);

    expect(models.create('index.vue')).toBeNull();
    expect(models.create(' / ')).toBeNull();
    expect(models.paths.value).toEqual(['components/Badge.vue', 'index.vue', 'lib/helper.ts']);
  });

  it('moves a file to its new path with its edited text, and the old path is gone everywhere', () => {
    const models = open(FILES);

    models.modelOf('lib/helper.ts')?.setValue('export const three: number = 3;\n');

    expect(models.rename('lib/helper.ts', 'lib/numbers.ts')).toBe('lib/numbers.ts');

    expect(models.paths.value).toEqual(['components/Badge.vue', 'index.vue', 'lib/numbers.ts']);

    expect(models.snapshot()).toEqual({
      'index.vue': FILES['index.vue'],
      'components/Badge.vue': FILES['components/Badge.vue'],
      'lib/numbers.ts': 'export const three: number = 3;\n',
    });

    expect(uris()).not.toContain('file:///lib/helper.ts');
  });

  it('refuses a rename onto a taken path', () => {
    const models = open(FILES);

    expect(models.rename('lib/helper.ts', 'index.vue')).toBeNull();
    expect(models.snapshot()).toEqual(FILES);
  });

  it('deletes a file from the list, from Save and from Monaco, and reports it as an edit', () => {
    let edits = 0;
    const models = open(FILES, () =>
      edits++);

    expect(models.remove('components/Badge.vue')).toBe(true);

    expect(models.paths.value).toEqual(['index.vue', 'lib/helper.ts']);
    expect(Object.keys(models.snapshot())).toEqual(['index.vue', 'lib/helper.ts']);
    expect(uris()).not.toContain('file:///components/Badge.vue');
    expect(edits).toBe(1);
  });

  it('reports a keystroke in a file added later as an edit', () => {
    let edits = 0;
    const models = open(FILES, () =>
      edits++);

    models.create('extra.ts');
    models.modelOf('extra.ts')?.setValue('export {};\n');

    expect(edits).toBe(2);
  });

  it('removes its models from Monaco when its scope ends', () => {
    open(FILES);
    expect(monaco.editor.getModel(monaco.Uri.parse('file:///index.vue'))).not.toBeNull();

    scopes.splice(0).forEach((scope) => scope.stop());

    expect(monaco.editor.getModels().map((model) => model.uri.toString())).not.toContain('file:///index.vue');
  });
});
