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

import { globalIgnores } from 'eslint/config';
import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript';
import pluginVue from 'eslint-plugin-vue';
import pluginPlaywright from 'eslint-plugin-playwright';
import pluginVitest from '@vitest/eslint-plugin';
import pluginOxlint from 'eslint-plugin-oxlint';
import pluginVueI18n from '@intlify/eslint-plugin-vue-i18n';
import pluginUnusedImports from 'eslint-plugin-unused-imports';
import pluginStylistic from '@stylistic/eslint-plugin';
import pluginBetterTailwind from 'eslint-plugin-better-tailwindcss';
import * as jsoncParser from 'jsonc-eslint-parser';
import { env } from 'node:process';

import { arrowTernaryBody } from './eslint-rules/arrow-ternary-body';
import { bodyShape } from './eslint-rules/body-shape';
import { maxCallNesting } from './eslint-rules/max-call-nesting';
import { noRedundantTypeAnnotation } from './eslint-rules/no-redundant-type-annotation';
import { trailingArrowArgument } from './eslint-rules/trailing-arrow-argument';
import { membersPerLine } from './eslint-rules/members-per-line';
import { genericOverAnnotation } from './eslint-rules/generic-over-annotation';
import { namedPollers } from './eslint-rules/named-pollers';
import { noRawErrorMessage } from './eslint-rules/no-raw-error-message';
import { noStrictNullOnOptional } from './eslint-rules/no-strict-null-on-optional';

// The Tailwind plugin answers through a sync worker that gives up after 30 s. On a busy machine a whole-tree run
// crashed on that ("Atomics.wait() failed: timed-out") before it judged one rule, 2026-12-04 and -05.
env.SYNCKIT_TIMEOUT ??= '300000';

const pluginApp = {
  rules: {
    'arrow-ternary-body': arrowTernaryBody,
    'body-shape': bodyShape,
    'max-call-nesting': maxCallNesting,
    'no-redundant-type-annotation': noRedundantTypeAnnotation,
    'trailing-arrow-argument': trailingArrowArgument,
    'members-per-line': membersPerLine,
    'generic-over-annotation': genericOverAnnotation,
    'named-pollers': namedPollers,
    'no-raw-error-message': noRawErrorMessage,
    'no-strict-null-on-optional': noStrictNullOnOptional,
  },
};

// The views that still print a raw error message, with how many times. It only shrinks: move a place to errorText
// or errorToast and lower its count, or drop the line at zero.
const rawErrorMessages = {
  'src/views/dashboard/admin/components/PlatformActionDefaults.vue': 1,
  'src/views/dashboard/admin/components/PlatformBuiltinReplyDefaults.vue': 1,
  'src/views/dashboard/admin/components/PlatformEventResponseDefaults.vue': 1,
  'src/views/dashboard/admin/components/PlatformTtsVoiceDefault.vue': 1,
  'src/views/dashboard/admin/components/ProviderCredentialRow.vue': 2,
  'src/views/dashboard/analytics/RecapPreview.vue': 1,
  'src/views/dashboard/chat/components/ChatIdentityPanel.vue': 1,
  'src/views/dashboard/overlays/components/useDraftSchema.ts': 1,
  'src/views/dashboard/settings/ad-scheduler/AdSchedulerView.vue': 1,
  'src/views/dashboard/settings/automod/AutomodView.vue': 1,
  'src/views/dashboard/settings/automod/TwitchAutomodPanel.vue': 1,
  'src/views/dashboard/settings/spam-defense/SpamDefenseView.vue': 1,
  'src/views/dashboard/settings/webhooks/components/EgressAllowlistCard.vue': 3,
  'src/views/dashboard/visual-editor/components/WidgetFrame.vue': 1,
} as const satisfies Record<string, number>;

// The queries that may ask again on a timer, each with the reason. Anything else waits for a server push.
const allowedPollers = [
  // They pass the interval of their caller on.
  'channelQuery',
  'channelPages',
  'useBotSetup',
  // The person finishes a sign-in in another window or on another device.
  'deviceApprovalQuery',
  'status',
  'arrival',
  // Outside services that send no event: viewer count, emotes, the chatter list, OBS stats, GitHub.
  'useHomeStats',
  'emotesFresh',
  'useChatParticipants',
  'useObsStats',
  'useUpdateCheck',
  // A program or a tab on the streamer's side that can close without a word: OBS and the voice listener.
  'useObsProbe',
  'useVoiceListenerState',
  // The switch and the stream of another channel send nothing to this one.
  'useMassBanChannels',
  // The bans and lifts run in the background and send no event.
  'useMassBanBatches',
  // Another bot server changes without an event: its new keys, and the moment it used a connection code.
  'useFederationServers',
  'useServerConnectionProgress',
  // Numbers the server counts without an event, read only while their page is open.
  'useActionRequired',
  'useAdScheduler',
  'useAutomationTokens',
  'useResourceLimits',
  'useUsageMetrics',
  'useRewardTimers',
  'useAdminStats',
  'useAdminSystemStatus',
  'useAdminEventSubHealth',
  'usePublishJob',
];

// To allow more languages other than `ts` in `.vue` files, uncomment the following lines:
// import { configureVueProject } from '@vue/eslint-config-typescript'
// configureVueProject({ scriptLangs: ['ts', 'tsx'] })
// More info at https://github.com/vuejs/eslint-config-typescript/#advanced-setup

export default defineConfigWithVueTs(
  {
    name: 'app/files-to-lint',
    files: ['**/*.{vue,ts,mts,tsx}'],
  },

  // nnz-widget.d.ts is generated by the server's widget SDK emitter (DashboardWidgetSdkTypesTests).
  globalIgnores([
    '**/dist/**',
    '**/dist-e2e/**',
    '**/dist-ssr/**',
    '**/dev-dist/**',
    '**/coverage/**',
    'src/api/nnz-widget.d.ts',
  ]),

  ...pluginVue.configs['flat/essential'],
  vueTsConfigs.recommended,

  {
    // A .cjs file is CommonJS: require() is its import.
    name: 'app/commonjs',
    files: ['**/*.cjs'],
    rules: { '@typescript-eslint/no-require-imports': 'off' },
  },

  {
    ...pluginPlaywright.configs['flat/recommended'],
    files: ['e2e/**/*.{test,spec}.{js,ts,jsx,tsx}'],
  },

  {
    ...pluginVitest.configs.recommended,
    files: ['src/**/__tests__/*'],
  },

  // V17: every key must exist in the locale files, and no text is written in a template.
  {
    name: 'app/vue-i18n',
    files: ['src/**/*.{vue,ts}'],
    plugins: { '@intlify/vue-i18n': pluginVueI18n },
    settings: {
      'vue-i18n': {
        localeDir: [
          { pattern: './src/i18n/locales/*.json', localeKey: 'file' },
          { pattern: './src/views/*/*/i18n/*.json', localeKey: 'file' },
          { pattern: './src/views/*/*/*/i18n/*.json', localeKey: 'file' },
        ],
        messageSyntaxVersion: '^11.0.0',
      },
    },
    rules: {
      '@intlify/vue-i18n/no-missing-keys': 'error',
      '@intlify/vue-i18n/no-raw-text': 'error',
      '@intlify/vue-i18n/no-v-html': 'error',
    },
  },

  {
    // A key written twice in a locale file silently keeps the last one (2026-10-13: clearFocus
    // landed twice in the chat en.json and nl.json).
    name: 'app/vue-i18n-locales',
    files: ['src/i18n/locales/*.json', 'src/views/*/*/i18n/*.json'],
    languageOptions: { parser: jsoncParser },
    plugins: { '@intlify/vue-i18n': pluginVueI18n },
    settings: {
      'vue-i18n': {
        localeDir: [
          { pattern: './src/i18n/locales/*.json', localeKey: 'file' },
          { pattern: './src/views/*/*/i18n/*.json', localeKey: 'file' },
          { pattern: './src/views/*/*/*/i18n/*.json', localeKey: 'file' },
        ],
        messageSyntaxVersion: '^11.0.0',
      },
    },
    rules: {
      '@intlify/vue-i18n/no-duplicate-keys-in-locale': 'error',
    },
  },

  {
    // A Tailwind class has one canonical spelling (size-[18px] is size-4.5). The editor only hinted at it, so
    // arbitrary values piled up (Stoney 2026-11-13: "why are these not formatted?"); eslint --fix now rewrites them
    // with Tailwind's own canonicalizer. shadcn output stays as its CLI writes it.
    name: 'app/tailwind-canonical',
    files: ['src/**/*.{vue,ts}'],
    ignores: ['src/components/ui/**'],
    plugins: { 'better-tailwindcss': pluginBetterTailwind },
    // Without rootFontSize the canonicalizer cannot map px values to the spacing scale and reports nothing.
    settings: { 'better-tailwindcss': { entryPoint: 'src/styles/main.css', rootFontSize: 16 } },
    rules: {
      'better-tailwindcss/enforce-canonical-classes': 'error',
      // The canonical fix merges classes (px-2 py-2 -> p-2) and leaves the gap behind; this rule closes it.
      'better-tailwindcss/no-unnecessary-whitespace': 'error',
    },
  },

  {
    // shadcn-vue output is changed only through its CLI, so its own style is not linted.
    // Its English screen-reader labels never reach a page: structure.spec.ts fails a caller
    // that shows them.
    name: 'app/shadcn-generated',
    files: ['src/components/ui/**/*.{vue,ts}'],
    rules: {
      'vue/multi-word-component-names': 'off',
      '@intlify/vue-i18n/no-raw-text': 'off',
      '@typescript-eslint/no-explicit-any': 'off',
      '@typescript-eslint/no-unused-vars': 'off',
    },
  },

  {
    name: 'app/api-client-only-in-api',
    files: ['src/**/*.{vue,ts,tsx}'],
    ignores: ['src/api/**'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              regex: '(^|/)api/client(\\.ts)?$',
              message:
                'Only files in src/api/ may import the API client. Add a query function in src/api/<area>.ts instead.',
            },
          ],
        },
      ],
    },
  },

  {
    name: 'app/named-pollers',
    files: ['src/**/*.{vue,ts}'],
    ignores: ['src/**/__tests__/**'],
    plugins: { app: pluginApp },
    rules: { 'app/named-pollers': ['error', { allow: allowedPollers }] },
  },

  {
    name: 'app/no-raw-error-message',
    files: ['src/views/**/*.{vue,ts}'],
    ignores: ['src/**/__tests__/**'],
    plugins: { app: pluginApp },
    rules: { 'app/no-raw-error-message': ['error', { baseline: rawErrorMessages }] },
  },

  {
    // An unused import is deleted by `eslint --fix`, never by hand (owner 2026-10-13).
    name: 'app/unused-imports',
    files: ['src/**/*.{vue,ts}', 'e2e/**/*.ts', 'eslint-rules/**/*.ts'],
    ignores: ['src/components/ui/**'],
    plugins: { 'unused-imports': pluginUnusedImports },
    rules: {
      '@typescript-eslint/no-unused-vars': 'off',
      'unused-imports/no-unused-imports': 'error',
      'unused-imports/no-unused-vars': [
        'error',
        { vars: 'all', args: 'after-used', argsIgnorePattern: '^_', varsIgnorePattern: '^_' },
      ],
    },
  },

  {
    // A local whose annotation repeats its value's type drops it, and a generic call takes the
    // type as a generic instead of an annotation (owner 2026-10-13: "use generics wherever
    // supported").
    name: 'app/no-redundant-type-annotation',
    files: ['src/**/*.{vue,ts}'],
    ignores: ['src/components/ui/**', 'src/api/schema.d.ts'],
    languageOptions: {
      parserOptions: { projectService: true, extraFileExtensions: ['.vue'] },
    },
    plugins: { app: pluginApp },
    rules: {
      'app/no-redundant-type-annotation': 'error',
      'app/generic-over-annotation': 'error',
      // The server leaves an empty field out: `=== null` never matches it.
      'app/no-strict-null-on-optional': 'error',
      // Owner 2026-10-18: "use a linter to prevent deprecated code" (ts 6387 on ensureQueryData).
      '@typescript-eslint/no-deprecated': 'error',
    },
  },

  ...pluginOxlint.buildFromOxlintConfigFile('.oxlintrc.json'),

  {
    // ESLint is the one formatter (owner 2026-10-13: "can we not move the settings from prettier
    // into eslint so we don't have 2 tools fighting eachother"). The stylistic preset carries the
    // old Prettier settings; the house rules below refine it.
    name: 'app/format',
    files: ['src/**/*.{vue,ts}', 'e2e/**/*.ts', 'eslint-rules/**/*.ts', '*.ts'],
    ignores: ['src/components/ui/**', 'src/api/schema.d.ts'],
    plugins: { '@stylistic': pluginStylistic },
    rules: {
      ...pluginStylistic.configs.customize({
        indent: 2,
        quotes: 'single',
        semi: true,
        commaDangle: 'always-multiline',
        braceStyle: '1tbs',
        arrowParens: true,
        quoteProps: 'as-needed',
        jsx: false,
      }).rules,
      // Owner 2026-10-15: "never inline complex multi ternary chains, extract it to a local or
      // global depending on the use".
      'no-nested-ternary': 'error',
      '@stylistic/max-len': [
        'error',
        {
          code: 100,
          ignoreUrls: true,
          ignoreStrings: true,
          ignoreTemplateLiterals: true,
          ignoreRegExpLiterals: true,
          ignoreComments: true,
        },
      ],
    },
  },

  {
    // Vue templates keep their house shape: 2-space indent, double-quoted
    // attributes, one attribute per line once an element spans lines.
    name: 'app/format-vue-template',
    files: ['src/**/*.vue'],
    ignores: ['src/components/ui/**'],
    rules: {
      // vue/max-len below measures .vue files; the stylistic one would count class lists too.
      '@stylistic/max-len': 'off',
      'vue/no-restricted-syntax': [
        'error',
        {
          selector: 'ConditionalExpression ConditionalExpression',
          message: 'Name a ternary chain: move it to a computed or a function in the script.',
        },
      ],
      'vue/html-indent': ['error', 2],
      'vue/html-quotes': ['error', 'double'],
      'vue/html-closing-bracket-newline': 'error',
      'vue/html-closing-bracket-spacing': 'error',
      'vue/mustache-interpolation-spacing': 'error',
      'vue/no-multi-spaces': 'error',
      'vue/max-attributes-per-line': ['error', { singleline: { max: 4 }, multiline: { max: 1 } }],
      'vue/max-len': [
        'error',
        {
          code: 100,
          template: 100,
          ignoreUrls: true,
          ignoreStrings: true,
          ignoreTemplateLiterals: true,
          ignoreHTMLAttributeValues: true,
          ignoreComments: true,
        },
      ],
    },
  },

  {
    // A blank line sets apart each group of statements (owner 2026-10-13: "add some new lines
    // in between things"). `eslint --fix` adds them.
    name: 'app/blank-lines',
    files: ['src/**/*.{vue,ts}', 'e2e/**/*.ts', 'eslint-rules/**/*.ts'],
    ignores: ['src/components/ui/**', 'src/api/schema.d.ts'],
    plugins: { '@stylistic': pluginStylistic },
    rules: {
      '@stylistic/padding-line-between-statements': [
        'error',
        { blankLine: 'always', prev: '*', next: 'return' },
        { blankLine: 'always', prev: ['const', 'let'], next: '*' },
        { blankLine: 'any', prev: ['const', 'let'], next: ['const', 'let'] },
        { blankLine: 'always', prev: 'multiline-block-like', next: '*' },
        { blankLine: 'always', prev: '*', next: 'multiline-block-like' },
        // A call that spans lines stands apart too (owner 2026-10-13: "terrible for reading").
        { blankLine: 'always', prev: 'multiline-expression', next: '*' },
        { blankLine: 'always', prev: '*', next: 'multiline-expression' },
        { blankLine: 'always', prev: 'import', next: '*' },
        { blankLine: 'any', prev: 'import', next: 'import' },
        { blankLine: 'always', prev: '*', next: ['function', 'class', 'export'] },
        { blankLine: 'any', prev: 'export', next: 'export' },
        // Owner 2026-10-18: "what happened to my empty line rule?" Each overload stands apart.
        { blankLine: 'always', prev: ['function-overload', 'multiline-export'], next: '*' },
        { blankLine: 'always', prev: '*', next: ['function-overload', 'multiline-export'] },
        { blankLine: 'always', prev: '*', next: ['if', 'for', 'while', 'do', 'switch', 'try'] },
        { blankLine: 'always', prev: ['if', 'for', 'while', 'do', 'switch', 'try'], next: '*' },
      ],
    },
  },

  {
    // Owner 2026-10-13: a ternary puts `? a` and `: b` on their own lines, and an if body is a
    // bare exit on the if line, a returned value on the next line, or a block.
    name: 'app/layout',
    files: ['src/**/*.{vue,ts}', 'e2e/**/*.ts', 'eslint-rules/**/*.ts'],
    ignores: ['src/components/ui/**', 'src/api/schema.d.ts'],
    plugins: {
      '@stylistic': pluginStylistic,
      app: pluginApp,
    },
    rules: {
      '@stylistic/multiline-ternary': ['error', 'always'],
      '@stylistic/operator-linebreak': [
        'error',
        null,
        { overrides: { '?': 'before', ':': 'before' } },
      ],
      '@stylistic/indent': ['error', 2, { offsetTernaryExpressions: true }],
      'app/arrow-ternary-body': 'error',
      'app/body-shape': 'error',
      'app/trailing-arrow-argument': 'error',
      'app/max-call-nesting': 'error',
      'app/members-per-line': 'error',
    },
  },

  {
    // Owner 2026-10-13: "turn [...channelHandlers, ...communityHandlers, ...chatHandlers] into
    // merge(channelHandlers, communityHandlers, chatHandlers)".
    name: 'app/merge-lists',
    files: ['src/**/*.{vue,ts}'],
    ignores: ['src/components/ui/**', 'src/api/schema.d.ts'],
    rules: {
      'no-restricted-syntax': [
        'error',
        {
          selector:
            'ArrayExpression[elements.0.type=\'SpreadElement\'][elements.1.type=\'SpreadElement\']',
          message: 'Join lists with merge(a, b) from @/lib/array.',
        },
        {
          // Owner 2026-10-18: "STOP DOING THINGS BY HAND". A value that picks from a known set is narrowed
          // once, with oneOf(keysOf(TABLE), value), never cast to the table's keys.
          selector: 'TSAsExpression > TSTypeOperator[operator=\'keyof\']',
          message:
            'Narrow the value with oneOf(keysOf(TABLE), value) from @/lib/array instead of casting to keyof.',
        },
        {
          // Owner 2026-10-15: "i don't want any unknowns if the type can be infered, it is only allowed when the
          // argument MUST accept everything". Allowed without a comment: a catch variable and a type guard (its
          // input is anything by definition). Anything else types the real shape, or says why it must take anything
          // with an eslint-disable-next-line comment that carries the reason.
          selector:
            'TSUnknownKeyword:not(CatchClause TSUnknownKeyword, [returnType.typeAnnotation.type=\'TSTypePredicate\'] TSUnknownKeyword)',
          message:
            'Type the real shape. unknown is only for an input that must accept everything (catch variable, type guard).',
        },
      ],
    },
  },
  {
    // Tests build mocks and read untyped wire data; the rule guards the app code.
    name: 'app/no-unknown-tests',
    files: ['src/**/__tests__/**', 'src/**/*.spec.ts'],
    rules: {
      'no-restricted-syntax': [
        'error',
        {
          selector:
            'ArrayExpression[elements.0.type=\'SpreadElement\'][elements.1.type=\'SpreadElement\']',
          message: 'Join lists with merge(a, b) from @/lib/array.',
        },
        {
          selector: 'TSAsExpression > TSTypeOperator[operator=\'keyof\']',
          message:
            'Narrow the value with oneOf(keysOf(TABLE), value) from @/lib/array instead of casting to keyof.',
        },
      ],
    },
  },
);
