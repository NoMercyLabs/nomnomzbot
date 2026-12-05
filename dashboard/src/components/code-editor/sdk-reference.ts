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

// Builds the SDK side view from the same declaration text the language service checks the code against, so the
// list can never name a call the runtime does not have (server Assets/editor/sdk-reference.js, which lists only
// `declare const` roots). The server writes that text in one fixed shape (SdkRuntimeSurface): a block opens with
// `declare const x: {`, `interface X {` or `declare class X {`, a function is one `declare function` line, members
// sit one per line with an optional doc comment above them, and a member typed with an interface's name is a namespace.

export type SdkKind = 'namespace' | 'class' | 'function' | 'method' | 'property' | 'helper';

export type SdkNode = {
  name: string;
  path: string;
  kind: SdkKind;
  doc: string;
  // One per overload; empty for a namespace.
  signatures: string[];
  children: SdkNode[];
};

type Member = {
  name: string;
  kind: 'method' | 'property';
  // The type of a property, the name that makes it a namespace when an interface of that name exists.
  type: string;
  signature: string;
  doc: string;
};

type Block = {
  name: string;
  isClass: boolean;
  doc: string;
  members: Member[];
};

type Root = {
  name: string;
  type: string;
  kind: 'namespace' | 'class' | 'function';
  doc: string;
  signatures: string[];
};

const BLOCK_OPEN = /^(?:declare\s+const\s+(\w+)\s*:\s*\{|(?:export\s+)?interface\s+(\w+)(?:<[^>]*>)?(?:\s+extends\s+[^{]+)?\s*\{|declare\s+class\s+(\w+)(?:<[^>]*>)?(?:\s+extends\s+[^{]+)?\s*\{)$/;
const TYPED_GLOBAL = /^declare\s+const\s+(\w+)\s*:\s*(\w+)\s*;$/;
const FUNCTION_LINE = /^declare\s+function\s+(\w+)\b.*;$/;
const MODIFIERS = /^(?:static\s+|readonly\s+)+/;
const METHOD = /^(\w+)\??\s*(?:<[^(]*>)?\(/;
const PROPERTY = /^(\w+)\??\s*:\s*(.+?);?$/;

function braceDelta(line: string): number {
  let delta = 0;

  for (const char of line) {
    if (char === '{') {
      delta++;
    } else if (char === '}') {
      delta--;
    }
  }

  return delta;
}

function cleanDoc(lines: readonly string[]): string {
  return lines
    .map((line) => line.replace(/^\s*\/\*\*\s?/, '').replace(/\s*\*\/\s*$/, '').replace(/^\s*\*\s?/, ''))
    .join(' ')
    .replace(/\s+/g, ' ')
    .trim();
}

function withoutSemicolon(text: string): string {
  return text.replace(/;$/, '');
}

function parseMember(text: string, doc: string): Member | null {
  const bare = text.replace(MODIFIERS, '');
  const method = METHOD.exec(bare);

  if (method?.[1])
    return {
      name: method[1],
      kind: 'method',
      type: '',
      signature: withoutSemicolon(text),
      doc,
    };

  const property = PROPERTY.exec(bare);

  const [, propertyName, propertyType] = property ?? [];

  if (propertyName && propertyType)
    return {
      name: propertyName,
      kind: 'property',
      type: propertyType,
      signature: withoutSemicolon(text),
      doc,
    };

  return null;
}

type Declarations = {
  blocks: Map<string, Block>;
  roots: Root[];
};

// Reads every block, typed global and function out of the declaration text.
function parseDeclarations(dts: string) {
  const blocks = new Map<string, Block>();
  const roots: Root[] = [];
  let current: Block | null = null;
  let depth = 0;
  let docLines: string[] | null = null;
  let pendingDoc = '';

  for (const raw of dts.split('\n')) {
    const line = raw.trim();

    if (docLines !== null) {
      docLines.push(line);

      if (line.endsWith('*/')) {
        pendingDoc = cleanDoc(docLines);
        docLines = null;
      }

      continue;
    }

    if (depth <= 1 && line.startsWith('/**')) {
      if (line.endsWith('*/')) {
        pendingDoc = cleanDoc([line]);
      } else {
        docLines = [line];
      }

      continue;
    }

    if (depth === 0) {
      const open = BLOCK_OPEN.exec(line);

      const [, constName, interfaceName, className] = open ?? [];
      const name = constName
        ? `global:${constName}`
        : interfaceName ?? className;

      if (name) {
        current = {
          name,
          isClass: className !== undefined,
          doc: pendingDoc,
          members: [],
        };

        blocks.set(name, current);

        if (constName) {
          roots.push({
            name: constName,
            type: name,
            kind: 'namespace',
            doc: pendingDoc,
            signatures: [],
          });
        }

        if (className) {
          roots.push({
            name: className,
            type: name,
            kind: 'class',
            doc: pendingDoc,
            signatures: [],
          });
        }

        depth = 1;
      } else {
        readSingleLine(line, pendingDoc, roots);
      }

      if (line) {
        pendingDoc = '';
      }

      continue;
    }

    if (depth === 1 && current && line && line !== '}' && line !== '};') {
      const member = parseMember(line, pendingDoc);

      if (member) {
        current.members.push(member);
      }
    }

    if (line) {
      pendingDoc = '';
    }

    depth += braceDelta(line);

    if (depth <= 0) {
      depth = 0;
      current = null;
    }
  }

  return { blocks, roots } as const satisfies Declarations;
}

// A top-level line that is a whole declaration: a typed global, or a function (overloads share one root).
function readSingleLine(line: string, doc: string, roots: Root[]): void {
  const [, typedName, typedType] = TYPED_GLOBAL.exec(line) ?? [];

  if (typedName && typedType) {
    roots.push({
      name: typedName,
      type: typedType,
      kind: 'namespace',
      doc,
      signatures: [],
    });

    return;
  }

  const [, fnName] = FUNCTION_LINE.exec(line) ?? [];

  if (!fnName) return;

  const signature = withoutSemicolon(line.replace(/^declare\s+/, ''));
  const existing = roots.find((root) => root.kind === 'function' && root.name === fnName);

  if (existing) {
    existing.signatures.push(signature);
    existing.doc = existing.doc || doc;
  } else {
    roots.push({
      name: fnName,
      type: '',
      kind: 'function',
      doc,
      signatures: [signature],
    });
  }
}

function buildChildren(
  blocks: Map<string, Block>,
  path: string,
  block: Block,
  seen: ReadonlySet<string>,
): SdkNode[] {
  const children: SdkNode[] = [];
  const byName = new Map<string, SdkNode>();

  for (const member of block.members) {
    const memberPath = `${path}.${member.name}`;
    const nested = blocks.get(member.type);

    if (member.kind === 'property' && nested && !nested.isClass) {
      children.push(buildNamespace(blocks, memberPath, member.name, nested, member.doc, seen));

      continue;
    }

    // Overloads share one entry; the first written doc describes the call.
    const existing = byName.get(member.name);

    if (existing) {
      existing.signatures.push(member.signature);
      existing.doc = existing.doc || member.doc;

      continue;
    }

    const leaf: SdkNode = {
      name: member.name,
      path: memberPath,
      kind: member.kind,
      doc: member.doc,
      signatures: [member.signature],
      children: [],
    };

    byName.set(member.name, leaf);
    children.push(leaf);
  }

  return children;
}

function buildNamespace(
  blocks: Map<string, Block>,
  path: string,
  name: string,
  block: Block,
  doc: string,
  seen: ReadonlySet<string>,
): SdkNode {
  const node: SdkNode = {
    name,
    path,
    kind: 'namespace',
    doc: doc || block.doc,
    signatures: [],
    children: [],
  };

  if (seen.has(block.name))
    return node;

  node.children = buildChildren(blocks, path, block, new Set(seen).add(block.name));

  return node;
}

function buildRoot(blocks: Map<string, Block>, root: Root): SdkNode {
  const block = blocks.get(root.type);
  const node: SdkNode = {
    name: root.name,
    path: root.name,
    kind: root.kind,
    doc: root.doc || block?.doc || '',
    signatures: root.signatures,
    children: [],
  };

  if (block) {
    node.children = buildChildren(blocks, root.name, block, new Set([block.name]));
  }

  return node;
}

const HELPER_MAP_OPEN = /^interface\s+NnzTemplateHelperMap\s*\{$/;
const HELPER_ROW = /^'((?:[^'\\]|\\.)+)':\s*'((?:[^'\\]|\\.)*)';$/;
const HELPERS_ROOT = 'template helpers';

function unescapeLiteral(text: string): string {
  return text.replace(/\\(.)/g, '$1');
}

type HelperRow = {
  key: string;
  doc: string;
};

// The helper names live in one quoted-key block (NnzTemplateHelperMap): name to a one-line description.
function parseHelperRows(dts: string): HelperRow[] {
  const rows: HelperRow[] = [];
  let inMap = false;

  for (const raw of dts.split('\n')) {
    const line = raw.trim();

    if (!inMap) {
      inMap = HELPER_MAP_OPEN.test(line);

      continue;
    }

    if (line === '}') break;

    const [, key, doc] = HELPER_ROW.exec(line) ?? [];

    if (key !== undefined && doc !== undefined) {
      rows.push({ key: unescapeLiteral(key), doc: unescapeLiteral(doc) });
    }
  }

  return rows;
}

// The group of a helper is the text before its first dot; a name with no dot is a general helper.
function helperGroup(key: string): string {
  const dot = key.indexOf('.');

  return dot > 0
    ? key.slice(0, dot)
    : 'general';
}

function helperLeaf(row: HelperRow): SdkNode {
  const leaf: SdkNode = {
    name: row.key,
    path: row.key,
    kind: 'helper',
    doc: row.doc,
    signatures: [`{${row.key}}`],
    children: [],
  };

  return leaf;
}

function helperGroupNode(group: string, rows: readonly HelperRow[]): SdkNode {
  const node: SdkNode = {
    name: group,
    path: `${HELPERS_ROOT}.${group}`,
    kind: 'namespace',
    doc: '',
    signatures: [],
    children: rows.map(helperLeaf),
  };

  return node;
}

function buildHelperRoot(rows: readonly HelperRow[]): SdkNode {
  const groups = new Map<string, HelperRow[]>();

  for (const row of rows) {
    const group = helperGroup(row.key);

    groups.set(group, [...groups.get(group) ?? [], row]);
  }

  const children = [...groups.keys()]
    .sort()
    .map((group) => helperGroupNode(group, groups.get(group) ?? []));

  return {
    name: HELPERS_ROOT,
    path: HELPERS_ROOT,
    kind: 'namespace',
    doc: 'Names to write inside a template, as {name} or {name:argument}.',
    signatures: [],
    children,
  };
}

/**
 * The SDK as a tree: one root per global (a namespace, a class or a function), namespaces nested, each call with
 * its signatures and doc, then one template helpers root (grouped by namespace) when the declarations carry the map.
 */
export function buildSdkReference(dts: string): SdkNode[] {
  const { blocks, roots } = parseDeclarations(dts);
  const nodes = roots
    .filter((root) => root.kind === 'function' || blocks.has(root.type))
    .map((root) => buildRoot(blocks, root));
  const helpers = parseHelperRows(dts);

  return helpers.length > 0
    ? [...nodes, buildHelperRoot(helpers)]
    : nodes;
}

function matchesWords(node: SdkNode, words: readonly string[]): boolean {
  const text = `${node.path} ${node.signatures.join(' ')} ${node.doc}`.toLowerCase();

  return words.every((word) => text.includes(word));
}

function keepMatches(node: SdkNode, words: readonly string[]): SdkNode | null {
  if (node.children.length === 0)
    return matchesWords(node, words)
      ? node
      : null;

  const children = node.children
    .map((child) => keepMatches(child, words))
    .filter((child): child is SdkNode => child !== null);

  if (children.length > 0)
    return { ...node, children };

  // A class or a namespace whose own name matches stays whole.
  return matchesWords({
    ...node,
    signatures: [],
    doc: '',
  }, words)
    ? node
    : null;
}

/** The calls whose path, signature or doc holds every word of the filter, with their namespaces kept. */
export function filterSdkReference(tree: readonly SdkNode[], filter: string): SdkNode[] {
  const words = filter.toLowerCase().split(/\s+/).filter(Boolean);

  if (words.length === 0)
    return [...tree];

  return tree
    .map((node) => keepMatches(node, words))
    .filter((node): node is SdkNode => node !== null);
}

/** The text a click puts in the editor: a call gets its parentheses, a helper its braces, a value only its path. */
export function insertTextFor(node: SdkNode): string {
  if (node.kind === 'helper')
    return `{${node.path}}`;

  if (node.kind === 'method' || node.kind === 'function')
    return `${node.path}()`;

  return node.path;
}
