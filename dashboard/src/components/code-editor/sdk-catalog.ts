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

// The SDK reference as a flat list: each event, action, call, setting, template helper and JavaScript global, with
// its inputs, its result and the code Insert puts in the file. It is read from the declaration text the language
// service checks the code against (sdk-reference.ts), so it never names a thing that does not exist.
import {
  buildSdkReference,
  parseDeclarations,
  type SdkBlocks,
  type SdkMember,
  type SdkNode,
} from './sdk-reference';

export const SDK_GROUPS = [
  'events',
  'actions',
  'calls',
  'settings',
  'helpers',
  'javascript',
] as const satisfies string[];

export type SdkGroup = (typeof SDK_GROUPS)[number];

export type SdkField = {
  name: string;
  type: string;
  required: boolean;
  doc: string;
};

export type SdkEntry = {
  id: string;
  group: SdkGroup;
  // The name in code: an event or action name, or the path of a call.
  name: string;
  doc: string;
  // What an event brings, what a call or an action takes, or the members of a class.
  fields: SdkField[];
  // The type a call gives back; empty when there is none to name.
  result: string;
  resultFields: SdkField[];
  // A Monaco snippet.
  snippet: string;
};

const SETTINGS_PATH = /^(?:NomNomz|nnz)\.(?:settings\b|defineSettings$|onSettings$)/;
const BOT_ROOT = /^(?:NomNomz|nnz|bot)\b/;
const MAP_ROW = /^ {2}'([^']+)': (.+);$/;
const ACTION_OPEN = /^ {2}'([^']+)': \{$/;
const ACTION_FIELD = /^ {4}(\w+)(\??): (.+);$/;
const PARAMETER = /^(?:\.\.\.)?(\w+)(\??)\s*:\s*([\s\S]+)$/;

/** The code of a snippet with its placeholders filled in, as it lands in the file. */
export function plainCode(snippet: string): string {
  return snippet
    .replace(/\$\{\d+:((?:\\.|[^}\\])*)\}/g, '$1')
    .replace(/\$\d/g, '')
    .replace(/\\([$}\\])/g, '$1');
}

// The lines of one top-level interface, without its first and last line.
function blockLines(dts: string, name: string): string[] {
  const lines = dts.split('\n');
  const start = lines.indexOf(`interface ${name} {`);

  return start < 0
    ? []
    : lines.slice(start + 1, lines.indexOf('}', start));
}

function fieldOf(member: SdkMember) {
  return {
    name: member.name,
    type: member.kind === 'method'
      ? member.signature
      : member.type,
    required: !/^(?:readonly\s+)?\w+\?/.test(member.signature),
    doc: member.doc,
  } as const satisfies SdkField;
}

// Every member of the interfaces a type names, each name once.
function fieldsOfType(blocks: SdkBlocks, type: string): SdkField[] {
  const members = (type.match(/\bNnz\w+/g) ?? [])
    .flatMap((name) => blocks.get(name)?.members ?? []);

  return [...new Map(members.map((member) => [member.name, fieldOf(member)])).values()];
}

// Splits a parameter list at its own commas, not at those inside a nested type.
function splitParameters(text: string): string[] {
  const parts: string[] = [];
  let depth = 0;
  let part = '';

  for (const char of text.replaceAll('=>', '\u0000')) {
    if ('([{<'.includes(char)) {
      depth++;
    } else if (')]}>'.includes(char)) {
      depth--;
    }

    if (char === ',' && depth === 0) {
      parts.push(part);
      part = '';
    } else {
      part += char;
    }
  }

  return [...parts, part]
    .map((one) => one.replaceAll('\u0000', '=>').trim())
    .filter(Boolean);
}

// The index of the parenthesis that closes the one at `open`.
function closingParenthesis(text: string, open: number): number {
  let depth = 0;

  for (let at = open; at < text.length; at++) {
    if (text[at] === '(') {
      depth++;
    } else if (text[at] === ')') {
      depth--;
    }

    if (depth === 0)
      return at;
  }

  return text.length;
}

type Call = { parameters: SdkField[]; result: string };

function readCall(signature: string) {
  const open = signature.indexOf('(');
  const close = closingParenthesis(signature, open);
  const parameters = splitParameters(signature.slice(open + 1, close)).flatMap((text) => {
    const [, name, optional, type] = PARAMETER.exec(text) ?? [];

    return name && type
      ? [{
          name,
          type,
          required: !optional && !text.startsWith('...'),
          doc: '',
        }]
      : [];
  });

  return { parameters, result: signature.slice(close + 1).replace(/^\s*:\s*/, '') } as const satisfies Call;
}

function callCode(path: string, parameters: readonly SdkField[]): string {
  const inputs = parameters
    .filter((parameter) => parameter.required)
    .map((parameter, index) => `\${${index + 1}:${parameter.name}}`);

  return `${path}(${inputs.join(', ')})`;
}

// A value of the type to start from.
function startValue(type: string): string {
  const [literal] = /^'[^']*'/.exec(type) ?? [];

  if (literal)
    return literal;

  if (type.startsWith('number'))
    return '0';

  if (type.startsWith('boolean'))
    return 'true';

  if (type.endsWith('[]'))
    return '[]';

  return type.startsWith('string')
    ? '\'\''
    : '{\\}';
}

function actionCode(invoke: string, type: string, fields: readonly SdkField[]): string {
  const inputs = fields
    .filter((field) => field.required)
    .map((field, index) => `${field.name}: \${${index + 1}:${startValue(field.type)}}`);

  return inputs.length > 0
    ? `${invoke}('${type}', { ${inputs.join(', ')} })`
    : `${invoke}('${type}')`;
}

function eventEntries(dts: string, blocks: SdkBlocks): SdkEntry[] {
  return blockLines(dts, 'NnzWidgetEventMap').flatMap((line) => {
    const [, name, type] = MAP_ROW.exec(line) ?? [];

    return name && type
      ? [{
          id: `event:${name}`,
          group: 'events' as const,
          name,
          doc: '',
          fields: fieldsOfType(blocks, type),
          result: '',
          resultFields: [],
          snippet: `NomNomz.on('${name}', (data) => {\n\t$0\n});`,
        }]
      : [];
  });
}

function actionEntries(dts: string, blocks: SdkBlocks): SdkEntry[] {
  const isWidget = blocks.has('NnzOverlaySdk');
  const invoke = isWidget
    ? 'NomNomz.actions.invoke'
    : 'nnz.api.actions.invoke';
  const result = isWidget
    ? 'Promise<NnzActionResult>'
    : 'NnzApiActionResult';
  const actions = new Map<string, SdkField[]>();
  let fields: SdkField[] = [];

  for (const line of blockLines(dts, 'NnzActionParams')) {
    const [, action] = ACTION_OPEN.exec(line) ?? [];
    const [, name, optional, type] = ACTION_FIELD.exec(line) ?? [];

    if (action) {
      fields = [];
      actions.set(action, fields);
    } else if (name && type) {
      fields.push({
        name,
        type,
        required: !optional,
        doc: '',
      });
    }
  }

  return [...actions].map(([name, inputs]) => ({
    id: `action:${name}`,
    group: 'actions',
    name,
    doc: '',
    fields: inputs,
    result,
    resultFields: fieldsOfType(blocks, result),
    snippet: actionCode(invoke, name, inputs),
  }));
}

function groupOf(node: SdkNode): SdkGroup {
  if (node.kind === 'helper')
    return 'helpers';

  if (SETTINGS_PATH.test(node.path))
    return 'settings';

  return BOT_ROOT.test(node.path)
    ? 'calls'
    : 'javascript';
}

const SETTINGS_EXAMPLE = '({\n\tfields: [\n\t\t{ key: \'${1:title}\', type: \'text\', label: \'${2:Title}\', default: \'${3:Hello}\' },\n\t],\n});';

function nodeEntry(node: SdkNode, blocks: SdkBlocks): SdkEntry {
  const base = {
    id: node.path,
    group: groupOf(node),
    name: node.path,
    doc: node.doc,
  };
  const [signature = ''] = node.signatures;

  if (node.kind === 'class') {
    const members = blocks.get(node.name)?.members ?? [];
    const build = members.find((member) => member.name === 'constructor');
    const inputs = build
      ? readCall(build.signature).parameters
      : [];

    return {
      ...base,
      fields: members.filter((member) => member !== build).map(fieldOf),
      result: '',
      resultFields: [],
      snippet: callCode(`new ${node.name}`, inputs),
    };
  }

  if (node.kind === 'method' || node.kind === 'function') {
    const { parameters, result } = readCall(signature);

    return {
      ...base,
      fields: parameters,
      result,
      resultFields: fieldsOfType(blocks, result),
      snippet: node.name === 'defineSettings'
        ? `const settings = ${node.path}${SETTINGS_EXAMPLE}`
        : callCode(node.path, parameters),
    };
  }

  if (node.kind === 'helper')
    return helperEntry(node, blocks);

  const type = signature.replace(/^(?:readonly\s+)?\w+\??\s*:\s*/, '');

  return {
    ...base,
    fields: [],
    result: type,
    resultFields: fieldsOfType(blocks, type),
    snippet: node.path,
  };
}

// A helper is only text until the template resolver fills it in, so its code is the resolver call around it.
function helperEntry(node: SdkNode, blocks: SdkBlocks): SdkEntry {
  const isWidget = blocks.has('NnzOverlaySdk');
  const render = isWidget
    ? 'NomNomz.template.render'
    : 'nnz.template.render';

  return {
    id: `helper:${node.path}`,
    group: 'helpers',
    name: `{${node.path}}`,
    doc: node.doc,
    fields: [],
    result: isWidget
      ? 'Promise<string>'
      : 'string',
    resultFields: [],
    snippet: `${render}('{${node.path}}')`,
  };
}

// A class is one entry; a namespace stands for the calls in it.
function leaves(node: SdkNode): SdkNode[] {
  return node.kind === 'namespace' && node.children.length > 0
    ? node.children.flatMap(leaves)
    : [node];
}

/** Everything the code of this file can use, in the order of the groups. */
export function buildSdkCatalog(dts: string): SdkEntry[] {
  const { blocks } = parseDeclarations(dts);
  const entries = buildSdkReference(dts)
    // The same values as NomNomz.settings.
    .filter((root) => root.name !== 'WIDGET_SETTINGS')
    .flatMap(leaves)
    .map((node) => nodeEntry(node, blocks));

  return [eventEntries(dts, blocks), actionEntries(dts, blocks), entries].flat();
}
