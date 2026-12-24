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

import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';

import { parse } from '@vue/compiler-sfc';
import ts from 'typescript';

import { merge } from '@/lib/array';

const srcRoot = join(__dirname, '..');
const locales = ['en', 'nl'] as const;
const interpolationNode = 5;
const attributeProp = 6;

// The parts of the template AST this scan reads.
interface TemplateExpression {
  content: string;
}

interface TemplateProp {
  type: number;
  exp?: TemplateExpression;
  arg?: TemplateExpression;
  value?: TemplateExpression;
}

interface TemplateNode {
  type: number;
  props?: TemplateProp[];
  children?: TemplateNode[];
  content?: TemplateExpression | string;
}

interface SourceScan {
  // Plain strings, and templates as a pattern with a hole for each value.
  literals: Set<string>;
  patterns: Map<string, RegExp>;
  // First argument of t, te and $t: a key that no words file holds is a typo.
  calledKeys: Set<string>;
  imports: Set<string>;
  // The words folders this file loads itself with ensureWords.
  ensured: Set<string>;
}

export interface PageRoute {
  name: string;
  view: string;
  words: string[];
}

export interface MissingWord {
  locale: string;
  key: string;
  file: string;
}

function shown(path: string): string {
  return relative(srcRoot, path).replace(/\\/g, '/');
}

function sourceFiles(folder: string): string[] {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (!entry.isDirectory())
      return [path];

    return entry.name === '__tests__'
      ? []
      : sourceFiles(path);
  });
}

const allFiles = sourceFiles(srcRoot);

// ---- the words files

type Json = string | { [key: string]: Json };

function leaves(node: Json, path: string): string[] {
  if (typeof node === 'string')
    return [path];

  return Object.entries(node).flatMap(([key, value]) =>
    leaves(value, path === ''
      ? key
      : `${path}.${key}`));
}

function readKeys(folder: string, locale: string): Set<string> {
  const text = readFileSync(join(folder, `${locale}.json`), 'utf8');
  const words = JSON.parse(text) as Json;

  return new Set(leaves(words, ''));
}

const wordFolders = allFiles
  .filter((path) => path.endsWith('en.json') && shown(path).includes('i18n/'))
  .map((path) => dirname(path));

const keysByFolder = new Map(wordFolders.map((folder) => [
  folder,
  { en: readKeys(folder, 'en'), nl: readKeys(folder, 'nl') },
] as const));

const knownKeys = new Set([...keysByFolder.values()].flatMap(({ en }) => [...en]));
const sharedFolder = join(srcRoot, 'i18n', 'locales');

// ---- reading one source file

function resolveImport(from: string, specifier: string): string | null {
  if (!specifier.startsWith('.') && !specifier.startsWith('@/'))
    return null;

  const base = specifier.startsWith('@/')
    ? join(srcRoot, specifier.slice(2))
    : resolve(dirname(from), specifier);
  const candidates = [base, `${base}.ts`, join(base, 'index.ts')];

  return candidates.find((path) => /\.(?:ts|vue)$/.test(path) && existsSync(path)) ?? null;
}

function descendants(node: ts.Node, visit: (child: ts.Node) => void): void {
  visit(node);

  ts.forEachChild(node, (child) =>
    descendants(child, visit));
}

function parseTs(path: string, text: string): ts.SourceFile {
  return ts.createSourceFile(path, text, ts.ScriptTarget.Latest, true);
}

const descriptors = new Map<string, { script: string; template: TemplateNode | undefined }>();

function sections(path: string) {
  const known = descriptors.get(path);

  if (known !== undefined)
    return known;

  const text = readFileSync(path, 'utf8');
  const vue = path.endsWith('.vue')
    ? parse(text).descriptor
    : null;
  const read = vue === null
    ? { script: text, template: undefined }
    : {
        script: `${vue.script?.content ?? ''}\n${vue.scriptSetup?.content ?? ''}`,
        template: vue.template?.ast as TemplateNode | undefined,
      };

  descriptors.set(path, read);

  return read;
}

const sources = new Map<string, ts.SourceFile>();

function sourceOf(path: string): ts.SourceFile {
  const source = sources.get(path) ?? parseTs(path, sections(path).script);

  sources.set(path, source);

  return source;
}

function importedText(call: ts.Node): ts.Expression | null {
  const isImport = ts.isCallExpression(call) &&
    call.expression.kind === ts.SyntaxKind.ImportKeyword;

  return isImport
    ? call.arguments[0] ?? null
    : null;
}

function firstImport(node: ts.Node): ts.Expression | null {
  let found: ts.Expression | null = null;

  descendants(node, (child) => {
    found ??= importedText(child);
  });

  return found;
}

// Where a name is declared: in this file, or in the file it is imported from.
function declarationOf(path: string, name: string): { path: string; value: ts.Expression } {
  let found: { path: string; value: ts.Expression } | null = null;

  for (const statement of sourceOf(path).statements) {
    if (ts.isVariableStatement(statement)) {
      const { declarations } = statement.declarationList;
      const declared = declarations.find((item) => item.name.getText() === name);

      if (declared?.initializer !== undefined) {
        found = { path, value: declared.initializer };
      }
    }

    if (ts.isImportDeclaration(statement) && ts.isStringLiteral(statement.moduleSpecifier)) {
      const bindings = statement.importClause?.namedBindings;
      const isNamed = bindings !== undefined &&
        ts.isNamedImports(bindings) &&
        bindings.elements.some((element) => element.name.text === name);
      const target = isNamed
        ? resolveImport(path, statement.moduleSpecifier.text)
        : null;

      if (target !== null) {
        found = declarationOf(target, name);
      }
    }
  }

  if (found === null)
    throw new Error(`${shown(path)}: cannot find where ${name} is declared`);

  return found;
}

// `(locale) => import(`./i18n/${locale}.json`)`, written in place or named elsewhere, as the folder it reads.
function wordsFolder(path: string, loader: ts.Expression): string {
  if (ts.isIdentifier(loader)) {
    const declared = declarationOf(path, loader.text);

    return wordsFolder(declared.path, declared.value);
  }

  const target = firstImport(loader);

  if (target === null || !ts.isTemplateExpression(target))
    throw new Error(`${shown(path)}: cannot read the words loader ${loader.getText()}`);

  return resolve(dirname(path), dirname(`${target.head.text}x`));
}

function escaped(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function patternOf(template: ts.TemplateExpression): RegExp {
  const tail = template.templateSpans.map((span) => `.+${escaped(span.literal.text)}`).join('');

  return new RegExp(`^${escaped(template.head.text)}${tail}$`);
}

function readCall(path: string, call: ts.CallExpression, scan: SourceScan): void {
  const callee = call.expression.getText();
  const [first] = call.arguments;

  if (first === undefined) return;

  if (/^(?:\$?t|te|i18n\.global\.t)$/.test(callee) && ts.isStringLiteralLike(first)) {
    scan.calledKeys.add(first.text);
  }

  if (callee === 'ensureWords' || callee === 'useWords') {
    for (const loader of call.arguments) {
      scan.ensured.add(wordsFolder(path, loader));
    }
  }
}

// Texts with the shape of a key that no page shows: a category id the bot sends, compared only, and the
// storage name of a draft.
const notWords = new Set(['pipeline.category.economy', '`widget.${widget.id}`']);

function readCode(path: string, root: ts.Node, scan: SourceScan): void {
  descendants(root, (node) => {
    const isWord = !ts.isLiteralExpression(node) || !notWords.has(node.text);

    if (ts.isStringLiteralLike(node) && isWord) {
      scan.literals.add(node.text);
    }

    if (ts.isTemplateExpression(node) && node.head.text.includes('.') &&
      !notWords.has(node.getText())) {
      scan.patterns.set(node.getText(), patternOf(node));
    }

    if (ts.isCallExpression(node)) {
      readCall(path, node, scan);
    }
  });
}

function readTemplate(path: string, node: TemplateNode, scan: SourceScan): void {
  const expressions: string[] = [];

  if (node.type === interpolationNode && typeof node.content === 'object') {
    expressions.push(node.content.content);
  }

  for (const prop of node.props ?? []) {
    if (prop.type === attributeProp && prop.value !== undefined) {
      scan.literals.add(prop.value.content);
    } else if (prop.exp !== undefined) {
      expressions.push(prop.exp.content);
    }
  }

  for (const expression of expressions) {
    readCode(path, parseTs(path, `(${expression})`), scan);
  }

  for (const child of node.children ?? []) {
    readTemplate(path, child, scan);
  }
}

// A part is a whole file (`path`) or one export of a .ts file (`path#name`). A page that takes one helper
// from a file does not show the words of the other helpers in it.
function partPath(part: string): string {
  return part.split('#')[0] ?? part;
}

function importedPart(from: string, specifier: ts.Expression, name: string | null): string | null {
  const target = ts.isStringLiteralLike(specifier)
    ? resolveImport(from, specifier.text)
    : null;

  // A link to another page names its route; it does not show that page.
  if (target === null || /(?:^|\/)(?:route\.ts|router\/.*)$/.test(shown(target)))
    return null;

  return name === null || target.endsWith('.vue')
    ? target
    : `${target}#${name}`;
}

interface FileNames {
  // Each name the file imports, and the part it stands for.
  imported: Map<string, string>;
  // Each name the file declares, and its statement.
  declared: Map<string, ts.Statement>;
  // `export * from`: a name found nowhere else can be in one of these.
  forwarded: ts.Expression[];
}

function readImportNames(path: string, statement: ts.ImportDeclaration, names: FileNames): void {
  const clause = statement.importClause;
  const bindings = clause?.namedBindings;
  const taken: [string, string | null][] = [];

  if (clause === undefined || clause.phaseModifier === ts.SyntaxKind.TypeKeyword) return;

  if (clause.name !== undefined) {
    taken.push([clause.name.text, 'default']);
  }

  if (bindings !== undefined && ts.isNamespaceImport(bindings)) {
    taken.push([bindings.name.text, null]);
  }

  if (bindings !== undefined && ts.isNamedImports(bindings)) {
    for (const { isTypeOnly, name, propertyName } of bindings.elements) {
      if (!isTypeOnly) {
        taken.push([name.text, (propertyName ?? name).text]);
      }
    }
  }

  for (const [local, name] of taken) {
    const part = importedPart(path, statement.moduleSpecifier, name);

    if (part !== null) {
      names.imported.set(local, part);
    }
  }
}

function readExportNames(path: string, statement: ts.ExportDeclaration, names: FileNames): void {
  const { exportClause, moduleSpecifier } = statement;

  if (moduleSpecifier === undefined || statement.isTypeOnly) return;

  if (exportClause === undefined) {
    names.forwarded.push(moduleSpecifier);
  } else if (ts.isNamedExports(exportClause)) {
    for (const { name, propertyName } of exportClause.elements) {
      const part = importedPart(path, moduleSpecifier, (propertyName ?? name).text);

      if (part !== null) {
        names.imported.set(name.text, part);
      }
    }
  }
}

const namesByFile = new Map<string, FileNames>();

function namesOf(path: string): FileNames {
  const known = namesByFile.get(path);

  if (known !== undefined)
    return known;

  const names: FileNames = {
    imported: new Map(),
    declared: new Map(),
    forwarded: [],
  };

  for (const statement of sourceOf(path).statements) {
    if (ts.isImportDeclaration(statement)) {
      readImportNames(path, statement, names);
    } else if (ts.isExportDeclaration(statement)) {
      readExportNames(path, statement, names);
    } else if (ts.isVariableStatement(statement)) {
      for (const { name } of statement.declarationList.declarations) {
        names.declared.set(name.getText(), statement);
      }
    } else if (ts.isFunctionDeclaration(statement) || ts.isClassDeclaration(statement)) {
      names.declared.set(statement.name?.text ?? 'default', statement);
    } else if (ts.isExportAssignment(statement)) {
      names.declared.set('default', statement);
    }
  }

  namesByFile.set(path, names);

  return names;
}

function readDynamicImports(path: string, root: ts.Node, scan: SourceScan): void {
  descendants(root, (node) => {
    const specifier = importedText(node);
    const part = specifier === null
      ? null
      : importedPart(path, specifier, null);

    if (part !== null) {
      scan.imports.add(part);
    }
  });
}

function readWholeFile(path: string, scan: SourceScan): void {
  const { template } = sections(path);
  const { forwarded, imported } = namesOf(path);
  const whole = forwarded.map((specifier) => importedPart(path, specifier, null));

  readCode(path, sourceOf(path), scan);
  readDynamicImports(path, sourceOf(path), scan);

  for (const part of merge([...imported.values()], whole)) {
    if (part !== null) {
      scan.imports.add(part);
    }
  }

  if (template !== undefined) {
    readTemplate(path, template, scan);
  }
}

// One export: its own statement, and what that statement uses.
function readExport(path: string, name: string, scan: SourceScan): void {
  const { declared, forwarded, imported } = namesOf(path);
  const statement = declared.get(name);
  const elsewhere = imported.get(name);

  if (elsewhere !== undefined) {
    scan.imports.add(elsewhere);
  }

  if (statement === undefined) {
    const parts = elsewhere === undefined
      ? forwarded.map((specifier) => importedPart(path, specifier, name))
      : [];

    for (const part of parts) {
      if (part !== null) {
        scan.imports.add(part);
      }
    }

    return;
  }

  readCode(path, statement, scan);
  readDynamicImports(path, statement, scan);

  descendants(statement, (node) => {
    if (!ts.isIdentifier(node) || node.text === name) return;

    if (ts.isPropertyAccessExpression(node.parent) && node.parent.name === node) return;

    const used = imported.get(node.text);

    if (used !== undefined) {
      scan.imports.add(used);
    } else if (declared.has(node.text)) {
      scan.imports.add(`${path}#${node.text}`);
    }
  });
}

function emptyScan() {
  return {
    literals: new Set<string>(),
    patterns: new Map<string, RegExp>(),
    calledKeys: new Set<string>(),
    imports: new Set<string>(),
    ensured: new Set<string>(),
  } as const satisfies SourceScan;
}

const scans = new Map<string, SourceScan>();

function scanOf(part: string): SourceScan {
  const known = scans.get(part);

  if (known !== undefined)
    return known;

  const [path = part, name] = part.split('#');
  const scan = emptyScan();

  scans.set(part, scan);

  // The words module itself holds no key and its loaders are read where they are used.
  if (shown(path) === 'i18n/index.ts')
    return scan;

  if (name === undefined) {
    readWholeFile(path, scan);
  } else {
    readExport(path, name, scan);
  }

  return scan;
}

// ---- the keys one file shows

function matching(test: (key: string) => boolean): string[] {
  return [...knownKeys].filter(test);
}

// `viewer.me` in the menu table is the end of `frame.nav.viewer.me`, not the group of the viewer page.
const keyEnds = new Set([...knownKeys].flatMap((key) =>
  [...key.matchAll(/\./g)].map((dot) => key.slice(dot.index + 1))));

const neededByFile = new Map<string, Set<string>>();

// A literal can be a key, or the start of a group a shared component completes (`words="dashboard.timers"`).
function neededKeys(path: string): Set<string> {
  const known = neededByFile.get(path);

  if (known !== undefined)
    return known;

  const { calledKeys, literals, patterns } = scanOf(path);
  const dotted = [...literals].filter((text) => /^[\w-]+(?:\.[\w-]+)+$/.test(text));
  const groups = dotted.filter((text) => !knownKeys.has(text) && !keyEnds.has(text));
  const whole = dotted.filter((text) => knownKeys.has(text));
  const inGroups = groups.flatMap((group) => matching((key) => key.startsWith(`${group}.`)));
  const built = [...patterns.values()].flatMap((pattern) => matching((key) => pattern.test(key)));
  const keys = merge(
    [...calledKeys],
    whole,
    inGroups,
    built,
  );
  const needed = new Set(keys);

  neededByFile.set(path, needed);

  return needed;
}

// ---- the files one page shows, and the words that are there when each of them shows

function filesOf(view: string): string[] {
  const seen = new Set([view]);

  for (const path of seen) {
    for (const target of scanOf(path).imports) {
      seen.add(target);
    }
  }

  return [...seen];
}

// What a file loads itself, also through the composables it imports. Another component's words do not count:
// that component can be closed while this one shows.
function ownWords(path: string, seen: Set<string> = new Set()): Set<string> {
  seen.add(path);

  const { ensured, imports } = scanOf(path);
  const helpers = [...imports].filter((target) =>
    partPath(target).endsWith('.ts') && !seen.has(target));

  const brought = helpers.flatMap((helper) => [...ownWords(helper, seen)]);

  return new Set(merge([...ensured], brought));
}

function wordsAtEachFile(route: PageRoute, files: string[]): Map<string, Set<string>> {
  const importers = new Map(files.map((file) => [file, [] as string[]] as const));

  for (const file of files) {
    for (const target of scanOf(file).imports) {
      importers.get(target)?.push(file);
    }
  }

  const own = new Map(files.map((file) => [file, ownWords(file)] as const));
  const ready = new Map(files.map((file) => [file, new Set(keysByFolder.keys())] as const));
  const start = [sharedFolder, ...route.words];
  let shrank = true;

  // Start from everything and take away what one of the parents does not bring, until nothing changes.
  while (shrank) {
    shrank = false;

    for (const file of files) {
      const parents = file === route.view
        ? []
        : importers.get(file) ?? [];
      const [first, ...others] = parents.map((parent) => ready.get(parent) ?? new Set<string>());
      const inherited = [...first ?? []].filter((folder) =>
        others.every((other) => other.has(folder)));
      const brought = [...own.get(file) ?? []];
      const next = new Set(merge(start, inherited, brought));

      if (next.size !== ready.get(file)?.size) {
        ready.set(file, next);
        shrank = true;
      }
    }
  }

  return ready;
}

export function missingWords(route: PageRoute): MissingWord[] {
  const files = filesOf(route.view);
  const ready = wordsAtEachFile(route, files);

  return files.flatMap((file) => {
    const folders = [...ready.get(file) ?? []];
    const needed = [...neededKeys(file)];

    return locales.flatMap((locale) =>
      needed
        .filter((key) => !folders.some((folder) => keysByFolder.get(folder)?.[locale].has(key)))
        .map((key) => ({
          locale,
          key,
          file: shown(file),
        })));
  });
}

// ---- the routes

function propertyOf(route: ts.ObjectLiteralExpression, name: string): ts.Expression | undefined {
  const property = route.properties
    .filter((item) => ts.isPropertyAssignment(item))
    .find((item) => item.name.getText() === name);

  return property?.initializer;
}

function pageOf(name: string, path: string, component: ts.Expression): PageRoute {
  if (ts.isIdentifier(component)) {
    const declared = declarationOf(path, component.text);

    return pageOf(name, declared.path, declared.value);
  }

  const specifier = firstImport(component);
  const view = specifier !== null && ts.isStringLiteralLike(specifier)
    ? resolveImport(path, specifier.text)
    : null;

  if (view === null)
    throw new Error(`${shown(path)}: cannot read the page of route ${name}`);

  const words: string[] = [];

  descendants(component, (node) => {
    if (ts.isCallExpression(node) && node.expression.getText() === 'loadPage') {
      const [, ...loaders] = node.arguments;

      words.push(...loaders.map((loader) => wordsFolder(path, loader)));
    }
  });

  return {
    name,
    view,
    words,
  };
}

// A name made for several routes (`legal-${doc}`) reads as `legal-*`.
function routeName(name: ts.Expression): string {
  if (ts.isStringLiteralLike(name))
    return name.text;

  return ts.isTemplateExpression(name)
    ? `${name.head.text}*`
    : name.getText();
}

export function isNamed(route: PageRoute, name: string): boolean {
  return route.name.endsWith('*')
    ? name.startsWith(route.name.slice(0, -1))
    : name === route.name;
}

// Every route written in a route file or in the router folder; a layout is one too, named by its path.
export function pageRoutes(): PageRoute[] {
  const routes: PageRoute[] = [];
  const files = allFiles.filter((path) => /(?:^|\/)route\.ts$|^router\/\w+\.ts$/.test(shown(path)));

  for (const path of files) {
    descendants(sourceOf(path), (node) => {
      if (!ts.isObjectLiteralExpression(node)) return;

      const component = propertyOf(node, 'component');
      const name = propertyOf(node, 'name') ?? propertyOf(node, 'path');

      if (component === undefined || name === undefined) return;

      const label = routeName(name);

      routes.push(pageOf(label, path, component));
    });
  }

  return routes;
}
