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

import { describe, expect, it } from 'vitest';

// The server emitter's own output, the text the editor type-checks against.
import SCRIPT_SDK from '../../../../e2e/fixtures/sdk/script-command.d.ts.txt?raw';
import WIDGET_SDK from '../../../api/nnz-widget.d.ts?raw';
import { buildSdkCatalog, plainCode, type SdkEntry } from '../sdk-catalog';

const widget = buildSdkCatalog(WIDGET_SDK);
const script = buildSdkCatalog(SCRIPT_SDK);

function entry(catalog: readonly SdkEntry[], id: string): SdkEntry {
  const found = catalog.find((one) => one.id === id);

  if (!found)
    throw new Error(`no entry ${id}`);

  return found;
}

describe('the SDK catalog', () => {
  it('lists an event with the data it brings and the code that listens to it', () => {
    const cheer = entry(widget, 'event:cheer');

    expect(cheer.group).toBe('events');

    expect(cheer.fields.find((field) => field.name === 'bits')).toMatchObject({
      type: 'number',
      required: true,
    });

    expect(plainCode(cheer.snippet)).toBe('NomNomz.on(\'cheer\', (data) => {\n\t\n});');
  });

  it('gives an event with more than one shape the fields of them all, each once', () => {
    const names = entry(widget, 'event:game.resolved').fields.map((field) => field.name);

    expect(names.length).toBeGreaterThan(0);
    expect(new Set(names).size).toBe(names.length);
  });

  it('lists an action with its fields, and its code fills in only what is required', () => {
    const announce = entry(widget, 'action:announce');

    expect(announce.fields.map((field) => [field.name, field.required])).toEqual([
      ['message', true],
      ['color', false],
    ]);

    expect(plainCode(announce.snippet)).toBe('NomNomz.actions.invoke(\'announce\', { message: \'\' })');
    expect(plainCode(entry(widget, 'action:stop').snippet)).toBe('NomNomz.actions.invoke(\'stop\')');
  });

  it('runs an action the way a script does it in a script', () => {
    expect(plainCode(entry(script, 'action:announce').snippet))
      .toBe('NomNomz.api.actions.invoke(\'announce\', { message: \'\' })');

    expect(script.some((one) => one.group === 'events')).toBe(false);
  });

  it('lists a call with its inputs and what it gives back', () => {
    const image = entry(widget, 'NomNomz.image');

    expect(image.group).toBe('calls');

    expect(image.fields).toEqual([
      {
        name: 'url',
        type: 'string | null | undefined',
        required: true,
        doc: '',
      },
      {
        name: 'cssPx',
        type: 'number',
        required: true,
        doc: '',
      },
    ]);

    expect(image.result).toBe('string');
    expect(plainCode(image.snippet)).toBe('NomNomz.image(url, cssPx)');
  });

  it('shows what is in the result of a call', () => {
    const queue = entry(widget, 'NomNomz.data.queue');

    expect(queue.result).toBe('Promise<NnzMusicQueueItem[]>');
    expect(queue.resultFields.map((field) => field.name)).toContain('artist');
  });

  it('puts every settings call in one group, and lists no setting twice', () => {
    const settings = widget.filter((one) => one.group === 'settings').map((one) => one.id);

    expect(settings).toEqual(expect.arrayContaining(['NomNomz.settings', 'NomNomz.onSettings', 'NomNomz.defineSettings']));
    expect(widget.some((one) => one.id.startsWith('WIDGET_SETTINGS'))).toBe(false);
  });

  it('keeps a class as one entry with its members', () => {
    const url = entry(script, 'URL');

    expect(url.group).toBe('javascript');
    expect(url.fields.map((field) => field.name)).toContain('href');
    expect(plainCode(url.snippet)).toBe('new URL(url)');
  });

  it('puts a template helper in the code with the resolver call that fills it in', () => {
    const inWidget = entry(widget, 'helper:stream.title');
    const inScript = entry(script, 'helper:stream.title');

    expect(inWidget.name).toBe('{stream.title}');
    expect(inWidget.doc).not.toBe('');
    expect(plainCode(inWidget.snippet)).toBe('NomNomz.template.render(\'{stream.title}\')');
    expect(inWidget.result).toBe('Promise<string>');
    expect(plainCode(inScript.snippet)).toBe('NomNomz.template.render(\'{stream.title}\')');
    expect(inScript.result).toBe('string');
  });

  it('has one entry per id', () => {
    for (const catalog of [widget, script]) {
      expect(new Set(catalog.map((one) => one.id)).size).toBe(catalog.length);
    }
  });
});
