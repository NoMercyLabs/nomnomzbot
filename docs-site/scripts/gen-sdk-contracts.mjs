// Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// Generate the lookup blocks from the product's committed SDK declarations.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createContext, runInContext } from 'node:vm';
import { globSync } from 'glob';
import ts from 'typescript';

const docsRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const sourceRoot = resolve(process.env.NOMNOMZBOT_SOURCE ?? resolve(docsRoot, '..'));
const infraRoot = resolve(sourceRoot, 'server/src/NomNomzBot.Infrastructure');
const outputIndex = process.argv.indexOf('--output');
const pagePath = outputIndex === -1 ? resolve(docsRoot, 'src/content/reference/en/code/sdk-contracts.mdx') : resolve(process.argv[outputIndex + 1]);
const read = (path) => readFileSync(path, 'utf8').replaceAll('\r\n', '\n');
const infrastructureSources = globSync('**/*.cs', { cwd: infraRoot, ignore: ['**/Migrations/**'] }).map((file) => [file, read(resolve(infraRoot, file))]);
const infrastructureTexts = infrastructureSources.map(([, text]) => text);
let applicationSourceCache;
const applicationSources = () => applicationSourceCache ??= globSync('server/src/NomNomzBot.Application/**/*.cs', { cwd: sourceRoot }).map((file) => read(resolve(sourceRoot, file)));
const classSource = (sources, className) => sources.find((text) => new RegExp(`\\b(?:class|record) ${className}\\b`).test(text));
// The value of `Owner.Member` in the source that declares Owner.
function stringConstant(expression) {
  const [member, owner] = expression.split('.').reverse();
  const source = owner ? classSource(infrastructureTexts, owner) ?? classSource(applicationSources(), owner) : '';
  const constant = new RegExp(`const string ${member} = ("[^"\\n]+");`).exec(source ?? '');
  return constant ? JSON.parse(constant[1]) : undefined;
}
const check = process.argv.includes('--check');
const widgetSource = read(resolve(sourceRoot, 'dashboard/src/api/nnz-widget.d.ts'));
const runtimeSource = read(resolve(infraRoot, 'DevPlatform/SdkRuntimeSurface.cs'));
const parse = (source, file = 'nnz.d.ts') => ts.createSourceFile(file, source, ts.ScriptTarget.Latest, true, ts.ScriptKind.TS);
const widget = parse(widgetSource);
const declarations = new Map(widget.statements.filter((node) => node.name).map((node) => [node.name.text, node]));
const requireDeclaration = (name) => {
  const node = declarations.get(name);
  if (!node) throw new Error(`Missing SDK declaration: ${name}`);
  return node;
};
const propertyName = (node) => node.name.text;
const members = (name) => [...requireDeclaration(name).members];
// The server test DashboardWidgetSdkTypesTests proves this map equals what the server emits.
const actionMap = members('NnzActionParams');
const eventMap = members('NnzWidgetEventMap');

function staticStrings(methodName) {
  const start = runtimeSource.search(new RegExp(`(?:public|private) static [^\\n]*\\b${methodName}\\(`));
  if (start === -1) throw new Error(`Missing SDK runtime emitter ${methodName}`);
  const following = runtimeSource.slice(start).search(/\n    (?:public|private) static /);
  const body = runtimeSource.slice(start, following === -1 ? undefined : start + following);
  // The one interpolation a script declaration has is the settings type, which is its default on this page.
  const settingsDefault = /string settingsType = "([^"]+)"/.exec(body)?.[1];
  const literalBody = settingsDefault
    ? body.replaceAll(/\$"([^"{}]*)\{settingsType\}([^"{}]*)"/g, (_, before, after) => `"${before}${settingsDefault}${after}"`)
    : body;
  const calls = [...literalBody.matchAll(/sb\.Append(Line)?\(\s*("(?:[^"\\]|\\.)*"|'[^']'|)\s*\);/g)];
  const total = [...literalBody.matchAll(/sb\.Append(?:Line)?\(/g)].length;
  if (total !== calls.length) throw new Error(`${methodName}: nonliteral SDK declarations require review`);
  return calls.map((call) => (call[2] ? call[2].startsWith("'") ? call[2].slice(1, -1) : JSON.parse(call[2]) : '') + (call[1] ? '\n' : '')).join('');
}

function verifyWidgetEvents() {
  const registry = read(resolve(sourceRoot, 'server/src/NomNomzBot.Api/Hubs/Broadcasters/WidgetEventPayloadRegistry.cs'));
  const entries = [...registry.matchAll(/\bnew\(("[^"]+"|[\w.]+),\s*(?:typeof\((\w+)\)|null)(?:,\s*(\w+))?\)/g)];
  const constructorCount = [...registry.matchAll(/\bnew\s*(?:WidgetEventPayloadEntry\s*)?\(/g)].length;
  if (constructorCount !== entries.length) throw new Error('Unsupported widget event registry entry shape');
  const names = entries.map((match) => match[1].startsWith('"') ? JSON.parse(match[1]) : stringConstant(match[1]));
  if (names.some((name) => !name)) throw new Error('Unresolved widget event name');
  const declared = eventMap.map(propertyName);
  if (JSON.stringify(names.toSorted()) !== JSON.stringify(declared.toSorted())) throw new Error('Widget event registry/declaration mismatch');
  for (let i = 0; i < entries.length; i++) {
    const entry = entries[i];
    let type = entry[2] ? `Nnz${entry[2]}` : 'Record<string, NnzJsonValue>';
    if (entry[3]) {
      const variants = new RegExp(`\\b${entry[3]} =\\s*\\[([\\s\\S]*?)\\];`).exec(registry)?.[1];
      if (!variants) throw new Error(`Unresolved widget event variants: ${entry[3]}`);
      type = [...variants.matchAll(/typeof\((\w+)\)/g)].map((variant) => `Nnz${variant[1]}`).join(' | ');
    }
    const declaration = eventMap.find((event) => propertyName(event) === names[i]);
    if (declaration.type.getText(widget) !== type) throw new Error(`Widget event payload type changed: ${names[i]}`);
  }
}

const fieldCount = actionMap.reduce((total, action) => total + action.type.members.length, 0);
verifyWidgetEvents();
const metricMap = members('NnzStreamMetricMap');
const metricType = (type) => {
  const core = type.replace(/\?$/, '');
  if (core.startsWith('List<')) return metricType(core.slice(5, -1)) + '[]';
  if (['int', 'long', 'double'].includes(core)) return 'number';
  if (core === 'string') return 'string';
  if (core === 'bool') return 'boolean';
  if (/^StreamStats\w+Dto$/.test(core)) return 'NnzStream' + core.slice(11, -3);
  throw new Error(`Unresolved stream metric result type: ${type}`);
};
const metrics = infrastructureSources.filter(([, source]) => /:\s*StreamMetric\s*</.test(source)).map(([file, source]) => {
  if ([...source.matchAll(/:\s*StreamMetric\s*</g)].length !== 1) throw new Error(`Unsupported metric declarations in ${file}`);
  const key = /string Key => "([^"]+)"/.exec(source)?.[1];
  const result = /:\s*StreamMetric<([\w?]+(?:<[\w?]+>)?)>/.exec(source)?.[1];
  if (!key || !result) throw new Error(`Unresolved stream metric producer: ${file}`);
  return { key, type: metricType(result), optional: result.endsWith('?') };
});
if (metrics.length !== metricMap.length) throw new Error('Stream metric count changed');
for (const metric of metrics) {
  const field = metricMap.find((entry) => propertyName(entry) === metric.key);
  if (!field || field.type.getText(widget) !== metric.type || Boolean(field.questionToken) !== metric.optional) throw new Error(`Stream metric declaration/producer mismatch: ${metric.key}`);
}
const scriptSource = [staticStrings('ScriptApiInterfaces'), staticStrings('AppendBatteryInterfaces'), staticStrings('AppendApiInterfaces'), staticStrings('ScriptGlobals')].join('\n');
const script = parse(scriptSource, 'script.d.ts');
if (script.parseDiagnostics.length || widget.parseDiagnostics.length) throw new Error('SDK declarations contain TypeScript syntax errors');
const scriptDeclarations = script.statements.filter((node) => ts.isInterfaceDeclaration(node) || ts.isVariableStatement(node));
const bootstrapFile = read(resolve(infraRoot, 'CustomCode/Jint/JintScriptExecutor.cs'));
const bootstrapParts = /const string Bootstrap =\s*(ScriptWebGlobals\.Source\s*\+\s*)?"""\n([\s\S]*?)\n\s*""";/.exec(bootstrapFile);
if (!bootstrapParts) throw new Error('Script bootstrap source changed');
let webGlobals = '';
if (bootstrapParts[1]) {
  const webGlobalsFile = read(resolve(infraRoot, 'CustomCode/Jint/ScriptWebGlobals.cs'));
  const webGlobalsSource = /const string Source = """\n([\s\S]*?)\n\s*""";/.exec(webGlobalsFile)?.[1];
  if (!webGlobalsSource) throw new Error('Script web globals source changed');
  webGlobals = `${webGlobalsSource}\n`;
}
const bootstrap = webGlobals + bootstrapParts[2];
const sandbox = createContext({ __argsJson: '[]', __settingsJson: '{}', __call: () => null, __getVar: () => null, __setVar() {}, __send() {}, __stop() {}, __log() {}, __sleep() {}, __timerAdd: () => 0, __timerClear() {}, __nowMs: () => 0, __randomHex: () => '' });
runInContext(bootstrap, sandbox, { timeout: 1000 });
const scriptInterfaces = new Map(scriptDeclarations.filter(ts.isInterfaceDeclaration).map((node) => [node.name.text, node]));
function verifyMembers(value, node, path, interfaces = scriptInterfaces, source = script) {
  const names = [...new Set(node.members.map(propertyName))].toSorted();
  if (JSON.stringify(Object.keys(value).toSorted()) !== JSON.stringify(names)) throw new Error(`Script runtime/declaration members differ at ${path}`);
  for (const member of node.members) {
    const name = propertyName(member);
    if (ts.isMethodSignature(member) && typeof value[name] !== 'function') throw new Error(`Script runtime method missing: ${path}.${name}`);
    const typeName = ts.isPropertySignature(member) && member.type && ts.isTypeReferenceNode(member.type) ? member.type.typeName.getText(source) : null;
    if (typeName && interfaces.has(typeName)) verifyMembers(value[name], interfaces.get(typeName), `${path}.${name}`, interfaces, source);
  }
}
const scriptGlobal = scriptDeclarations.filter(ts.isVariableStatement).flatMap((node) => [...node.declarationList.declarations]).find((node) => node.name.getText(script) === 'NomNomz');
if (!scriptGlobal || !ts.isTypeLiteralNode(scriptGlobal.type)) throw new Error('Missing NomNomz global declaration');
verifyMembers(sandbox.NomNomz, scriptGlobal.type, 'NomNomz');
const overlayController = read(resolve(sourceRoot, 'server/src/NomNomzBot.Api/Controllers/OverlaySdkController.cs'));
const overlayScript = /const string Sdk = """\n([\s\S]*?)\n\s*""";/.exec(overlayController)?.[1];
if (!overlayScript) throw new Error('Overlay SDK script source changed');
const window = { WIDGET_TOKEN: 'offline-fixture', WIDGET_ID: 'offline-widget', WIDGET_SETTINGS: {}, WIDGET_NAME: 'Offline fixture', addEventListener() {} };
const overlaySandbox = createContext({ window, location: { search: '', protocol: 'https:', host: 'offline.invalid' }, URLSearchParams, setInterval() {}, fetch: () => new Promise(() => {}), console: { error() {} } });
// The page runs the settings values first and puts the look script inside the SDK, so this run does the same.
const widgetContent = (file) => read(resolve(infraRoot, 'Content/Widgets', file));
const servedOverlayScript = overlayScript.replace('__SDK_LOOK__', () => widgetContent('Theme/overlay-look.js'));
runInContext(widgetContent('Html/settings-values.js'), overlaySandbox, { timeout: 1000 });
runInContext(servedOverlayScript, overlaySandbox, { timeout: 1000 });
verifyMembers(window.NomNomz, requireDeclaration('NnzOverlaySdk'), 'NomNomz', declarations, widget);
// The guide sits beside the reference page, so --output moves both.
const guidePath = resolve(dirname(pagePath), 'sdk-widgets-actions-templates.mdx');
const guide = read(guidePath);
const [intro, rest] = guide.split('### Action parameters\n');
const section = rest?.split(/\n###? /)[0];
if (!section) throw new Error('Missing action summary in the SDK guide');
const table = /(?:^\| `[^`]+` \| [^\n]+ \|\n?)+/m.exec(section);
if (!table) throw new Error('Missing action table in the SDK guide');
// One row per action: a required parameter is bold.
const rows = actionMap.map((action) => {
  const fields = [...action.type.members].map((field) => (field.questionToken ? `\`${propertyName(field)}\`` : `**\`${propertyName(field)}\`**`));
  return `| \`${propertyName(action)}\` | ${fields.join(', ') || 'None'} |\n`;
});
const written = `${intro}### Action parameters\n${rest.replace(table[0], () => rows.join(''))}`;
if (check && written !== guide) throw new Error('SDK guide action table differs from current product declarations; regenerate it.');
if (!check) writeFileSync(guidePath, written);
const clean = (node, source) => node.getText(source).replace(/\/\*\*[\s\S]*?\*\//g, '').replace(/^\s*\n/gm, '').trim();
const fence = (source) => `\n\`\`\`ts\n${source}\n\`\`\`\n`;
const details = (title, source) => `<details>\n<summary>${title}</summary>\n${fence(source)}\n</details>\n`;
const cell = (value) => '`' + value.replaceAll('|', '\\|').replaceAll('`', '\\`') + '`';

const scriptSection = scriptDeclarations.map((node) => details(node.name?.text ?? 'NomNomz', clean(node, script))).join('\n');
const widgetNames = ['NnzOverlaySdk', 'NnzEventMeta', 'NnzOverlayActions', 'NnzActionResult', 'NnzOverlayData', 'NnzMusicQueueItem', 'NnzOverlaySpotify', 'NnzOverlayTemplate', 'NnzOverlayWidget'];
const widgetSection = widgetNames.map((name) => details(name, clean(requireDeclaration(name), widget))).join('\n');
const actionSection = '| Action type | Parameters |\n| --- | --- |\n' + actionMap.map((action) => `| ${cell(propertyName(action))} | ${action.type.members.length ? [...action.type.members].map((member) => cell(clean(member, widget))).join('<br />') : 'No fields.'} |`).join('\n') + '\n\n' + details('NnzActionsWithOptionalParams', clean(requireDeclaration('NnzActionsWithOptionalParams'), widget));
const eventSection = '| Event name | Payload type |\n| --- | --- |\n' + eventMap.map((event) => `| ${cell(propertyName(event))} | ${cell(event.type.getText(widget))} |`).join('\n') + '\n\n' + details('NnzWidgetAnyEvent', clean(requireDeclaration('NnzWidgetAnyEvent'), widget));
const excluded = new Set([...widgetNames, 'NnzActionParams', 'NnzWidgetEventMap', 'NnzEventMap', 'NnzTemplateHelperMap', 'NnzStreamMetricMap', 'NnzStreamStatsOptions']);
const payloadSection = [...declarations].filter(([name, node]) => ts.isInterfaceDeclaration(node) && !excluded.has(name) && !name.startsWith('NnzStream')).map(([name, node]) => details(name, clean(node, widget))).join('\n');
const metricNames = [...declarations.keys()].filter((name) => name.startsWith('NnzStream'));
const metricSection = metricNames.map((name) => details(name, clean(requireDeclaration(name), widget))).join('\n');
const page = read(pagePath);
let output = page;
for (const [name, content] of Object.entries({ SCRIPT: scriptSection, WIDGET: widgetSection, ACTIONS: actionSection, EVENTS: eventSection, PAYLOADS: payloadSection, METRICS: metricSection })) {
  const begin = `{/* SDK ${name} BEGIN */}`;
  const end = `{/* SDK ${name} END */}`;
  if (!output.includes(begin) || !output.includes(end)) throw new Error(`Missing generated marker: ${name}`);
  output = output.slice(0, output.indexOf(begin) + begin.length) + '\n\n' + content + '\n\n' + output.slice(output.indexOf(end));
}
if (check && output !== page) throw new Error('SDK reference differs from current product declarations; regenerate it.');
if (!check) writeFileSync(pagePath, output);
console.log(`SDK contract ${check ? 'check' : 'generation'} passed: ${actionMap.length} actions, ${fieldCount} fields, ${eventMap.length} widget events, ${metrics.length} metrics, ${scriptDeclarations.filter(ts.isInterfaceDeclaration).length} script interfaces; source ${relative(docsRoot, sourceRoot)}.`);
