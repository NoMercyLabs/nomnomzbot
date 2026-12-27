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

import {
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import type { MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import type {
  BuildError,
  EditorOutcome,
  TestRunResult,
  TestTrigger,
  VersionsPage,
} from '@/composables/useEditorBridge';

import { channelQuery, refusal } from './channelQuery';
import type { components } from './schema';
import { client } from './client';
import { rowName, type KeyParts } from '@/lib/array';

import { problemError } from './errors';

export type CodeScriptSummary = components['schemas']['CodeScriptSummary'];
export type CodeScriptDetail = components['schemas']['CodeScriptDetail'];
export type ScriptProject = components['schemas']['Project'];
export type CodeScriptVersion = components['schemas']['CodeScriptVersion'];
export type BlastRadius = components['schemas']['BlastRadius'];
export type ScriptLibrary = components['schemas']['ScriptLibrary'];
export type LibraryRebuild = components['schemas']['LibraryRebuild'];
export type ScriptTestRequest = components['schemas']['ScriptTestRunRequest'];
export type SaveScriptSettings = components['schemas']['SaveCodeScriptSettingsRequest'];
export type NewCodeScript = components['schemas']['CreateCodeScriptRequest'];

const version = '1';
const versionsPageSize = 25;

export const codeScriptsKey: string[] = ['code-scripts'];
export const codeScriptKey = (id: string | null): KeyParts => ['code-scripts', 'detail', id];

// The channel's scripts, first page. The bot reads the channel from the signed-in session, not from the path.
// A refusal (custom code switched off, no right) fails with the bot's reason; it is not an empty list.
export async function fetchCodeScripts(): Promise<CodeScriptSummary[]> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts', {
    params: { path: { version: '1' }, query: { PageSize: 100 } },
  });

  if (error !== undefined) {
    throw problemError('code scripts', response.status, error);
  }

  return [...(data?.data ?? [])];
}

export const codeScriptsOptions = () => ({
  queryKey: codeScriptsKey,
  queryFn: fetchCodeScripts,
});

export function useCodeScripts(): UseQueryReturnType<CodeScriptSummary[], Error> {
  return useQuery(codeScriptsOptions());
}

async function readScript(id: string): Promise<CodeScriptDetail> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/{id}', {
    params: { path: { version, id } },
  });

  if (error !== undefined || !data?.data)
    throw refusal('code script', error, response.status);

  return data.data;
}

export function useScriptDetail(
  id: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<CodeScriptDetail, Error> {
  return channelQuery(id, codeScriptKey, readScript);
}

export const newestVersionKey = (id: string | null): KeyParts => [...codeScriptKey(id), 'newest'];

// The last saved code, also when the bot refused it and the script runs an older version or none.
async function readNewestVersion(id: string): Promise<CodeScriptVersion | null> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/{id}/versions', {
    params: { path: { version, id }, query: { Page: 1, PageSize: 1 } },
  });

  if (error !== undefined)
    throw refusal('script versions', error, response.status);

  return data?.data?.[0] ?? null;
}

export function useNewestScriptVersion(
  id: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<CodeScriptVersion | null, Error> {
  return channelQuery(id, newestVersionKey, readNewestVersion);
}

export type ScriptPlan = components['schemas']['ScriptPlan'];

const scriptPlanKey = (channelId: string | null): KeyParts => ['code-scripts', 'plan', channelId];

// What the plan allows. The bot reads the channel from the session; the id only keys the cache.
async function readScriptPlan(): Promise<ScriptPlan> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/plan', {
    params: { path: { version } },
  });

  if (error !== undefined || !data?.data)
    throw refusal('code scripts', error, response.status);

  return data.data;
}

export function useScriptPlan(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ScriptPlan, Error> {
  return channelQuery(channelId, scriptPlanKey, readScriptPlan);
}

type EnabledChange = { id: string; isEnabled: boolean };

// The switch moves at once; a refusal puts it back and reaches the error inbox.
export function useSetScriptEnabled(): UseMutationReturnType<
  CodeScriptSummary[],
  Error,
  EnabledChange,
  number
> {
  const queries = useQueryClient();

  return useOptimisticSave<CodeScriptSummary[], EnabledChange>({
    describe: ({ id, isEnabled }, scripts) => ({
      key: isEnabled
        ? 'turnOnScript'
        : 'turnOffScript',
      params: { name: rowName(scripts, id, (script) => script.name) },
    }),
    queryKey: codeScriptsKey,
    mutationFn: async ({ id, isEnabled }: EnabledChange): Promise<CodeScriptSummary[]> => {
      const { error, response } = await client.PATCH('/api/v{version}/code-scripts/{id}/enabled', {
        params: { path: { version, id } },
        body: { isEnabled },
      });

      if (error !== undefined)
        throw refusal('code script switch', error, response.status);

      await queries.invalidateQueries({ queryKey: codeScriptKey(id) });

      return fetchCodeScripts();
    },
    apply: (
      current: CodeScriptSummary[] | undefined,
      { id, isEnabled }: EnabledChange,
    ): CodeScriptSummary[] =>
      (current ?? []).map((script) =>
        script.id === id
          ? { ...script, isEnabled } as const satisfies CodeScriptSummary
          : script,
      ),
  });
}

type SettingsChange = { id: string; values: SaveScriptSettings['values'] };

// The bot checks every key and value against the form the script declares; a refusal carries its reason.
// The mutation settles after the script is read again, so the form sees the stored values.
export function useSaveScriptSettings() {
  const queries = useQueryClient();

  return useMutation<void, Error, SettingsChange>({
    mutationFn: async ({ id, values }: SettingsChange): Promise<void> => {
      const { error, response } = await client.PUT('/api/v{version}/code-scripts/{id}/settings', {
        params: { path: { version, id } },
        body: { values },
      });

      if (error !== undefined)
        throw refusal('save script settings', error, response.status);
    },
    onSuccess: (_none: void, { id }: SettingsChange): Promise<void> =>
      queries.invalidateQueries({ queryKey: codeScriptKey(id) }),
  });
}

type RenameChange = { id: string; name: string };

// The id stays; the bot refuses an empty, too long or taken name with its reason, and a library with importers.
export function useRenameCodeScript() {
  const queries = useQueryClient();

  return useMutation<void, Error, RenameChange>({
    mutationFn: async ({ id, name }: RenameChange): Promise<void> => {
      const { error, response } = await client.PATCH('/api/v{version}/code-scripts/{id}/name', {
        params: { path: { version, id } },
        body: { name },
      });

      if (error !== undefined)
        throw refusal('rename code script', error, response.status);
    },
    onSuccess: async (_none: void, { id }: RenameChange): Promise<void> => {
      await queries.invalidateQueries({ queryKey: codeScriptKey(id) });
      await queries.invalidateQueries({ queryKey: codeScriptsKey });
    },
  });
}

// Resolves to the new script's id, or null when the bot does not echo it.
export function useCreateCodeScript() {
  const queries = useQueryClient();

  return useMutation<string | null, Error, NewCodeScript>({
    mutationFn: async (script: NewCodeScript): Promise<string | null> => {
      const { data, error, response } = await client.POST('/api/v{version}/code-scripts', {
        params: { path: { version } },
        body: script,
      });

      if (error !== undefined)
        throw refusal('create code script', error, response.status);

      // The document declares no body for create, so the envelope is typed here.
      const id = (data as { data?: { id?: string } | null } | undefined)?.data?.id;

      return typeof id === 'string'
        ? id
        : null;
    },
    onSuccess: (): Promise<void> => queries.invalidateQueries({ queryKey: codeScriptsKey }),
  });
}

export async function fetchBlastRadius(id: string): Promise<BlastRadius> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/code-scripts/{id}/blast-radius',
    {
      params: { path: { version, id } },
    },
  );

  if (error !== undefined || !data?.data)
    throw refusal('blast radius', error, response.status);

  return data.data;
}

// The blast radius is read again right before the delete: a script whose impact cannot be read is not deleted.
export function useDeleteCodeScript() {
  const queries = useQueryClient();

  return useMutation<void, Error, string>({
    mutationFn: async (id: string): Promise<void> => {
      await fetchBlastRadius(id);
      const { error, response } = await client.DELETE('/api/v{version}/code-scripts/{id}', {
        params: { path: { version, id } },
      });

      if (error !== undefined)
        throw refusal('delete code script', error, response.status);
    },
    onSuccess: async (_none: void, id: string): Promise<void> => {
      queries.removeQueries({ queryKey: codeScriptKey(id) });
      await queries.invalidateQueries({ queryKey: codeScriptsKey });
    },
  });
}

export type TestRunOutcome =
  | { kind: 'ok'; result: TestRunResult } |
  {
    kind: 'rateLimited';
    message: string;
    retryAfterSeconds: number | null;
  };

function retryWindow(response: Response): number | null {
  const seconds = Number(response.headers.get('Retry-After'));

  return Number.isFinite(seconds) && seconds > 0
    ? seconds
    : null;
}

// The dry-run result in the shape the editor and the runs panel read.
export function toTestRunResult(dto: components['schemas']['TestRunResult']) {
  const position = dto.errorPosition;
  const message = dto.error ?? '';

  return {
    success: dto.success,
    durationMs: Number(dto.durationMs),
    hostCallCount: Number(dto.hostCallCount),
    error: dto.error ?? null,
    chatOutput: dto.chatOutput ?? null,
    variablesSet: dto.variablesSet ?? null,
    timeline: (dto.timeline ?? []).map((entry) => ({
      ...entry,
      seq: Number(entry.seq),
    })),
    console: dto.console ?? null,
    effects: dto.capturedEffects.map((effect) => ({
      name: effect.name,
      argsPreview: effect.argsPreview,
    })),
    ...(position
      ? {
          errors: [
            {
              message,
              ...(position.file
                ? { file: position.file }
                : {}),
              line: Number(position.line),
              column: Number(position.column),
            },
          ],
        }
      : {}),
  } as const satisfies TestRunResult;
}

// A dry run: nothing it does reaches chat or the channel. Too many runs in a short time is an outcome, not an error.
export async function runScriptTest(
  id: string,
  request: ScriptTestRequest,
): Promise<TestRunOutcome> {
  const { data, error, response } = await client.POST(
    '/api/v{version}/code-scripts/{id}/test-run',
    {
      params: { path: { version, id } },
      body: request,
    },
  );

  if (response.status === 429) {
    const reason = (error as { message?: string | null } | undefined)?.message;

    return {
      kind: 'rateLimited',
      message: reason ?? `test run ${response.status}`,
      retryAfterSeconds: retryWindow(response),
    };
  }

  if (error !== undefined || !data?.data)
    throw refusal('test run', error, response.status);

  return { kind: 'ok', result: toTestRunResult(data.data) };
}

export function toEditorOutcome(outcome: TestRunOutcome) {
  return outcome.kind === 'ok'
    ? { ok: true, value: outcome.result } as const satisfies EditorOutcome<TestRunResult>
    : { ok: false, message: outcome.message } as const satisfies EditorOutcome<TestRunResult>;
}

export async function fetchTestTriggers(): Promise<TestTrigger[]> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/test-triggers', {
    params: { path: { version } },
  });

  if (error !== undefined)
    throw refusal('test triggers', error, response.status);

  return (data?.data ?? []).map((sample) => ({
    id: sample.id,
    label: sample.userDisplayName
      ? `${sample.responseKey} (${sample.userDisplayName})`
      : sample.responseKey,
    variables: sample.variables,
  }) as const satisfies TestTrigger);
}

// One page of a script's saved versions; `currentVersionId` marks the published one.
export async function fetchScriptVersions(
  id: string,
  currentVersionId: string | null,
  page: number,
): Promise<VersionsPage> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/{id}/versions', {
    params: { path: { version, id }, query: { Page: page, PageSize: versionsPageSize } },
  });

  if (error !== undefined)
    throw refusal('script versions', error, response.status);

  return {
    versions: (data?.data ?? []).map((entry) => ({
      id: entry.id,
      version: Number(entry.version),
      validationStatus: entry.validationStatus,
      isCurrent: entry.id === currentVersionId,
    })),
    hasMore: data?.hasMore ?? false,
  };
}

// Publishing a library builds everything that uses it again; the answer names each one.
export async function publishScriptVersion(
  id: string,
  versionId: string,
): Promise<readonly LibraryRebuild[]> {
  const { data, error, response } = await client.POST(
    '/api/v{version}/code-scripts/{id}/versions/{versionId}/publish',
    {
      params: {
        path: {
          version,
          id,
          versionId,
        },
      },
    },
  );

  if (error !== undefined)
    throw refusal('publish version', error, response.status);

  return data?.data?.rebuilt ?? [];
}

// The published version cannot be deleted; the bot's reason says so.
export async function deleteScriptVersion(id: string, versionId: string): Promise<void> {
  const { error, response } = await client.DELETE(
    '/api/v{version}/code-scripts/{id}/versions/{versionId}',
    {
      params: {
        path: {
          version,
          id,
          versionId,
        },
      },
    },
  );

  if (error !== undefined)
    throw refusal('delete version', error, response.status);
}

export async function fetchScriptProject(id: string): Promise<ScriptProject | null> {
  const { data, error, response } = await client.GET('/api/v{version}/code-scripts/{id}/project', {
    params: { path: { version: '1', id } },
  });

  if (error !== undefined && response.status !== 404)
    throw refusal('script project', error, response.status);

  return data?.data ?? null;
}

export type SavedProject = {
  ok: boolean;
  message: string;
  errors?: BuildError[];
  rebuilt: readonly LibraryRebuild[];
};

// Validates, compiles and publishes the whole project. A refusal comes back with the bot's reason
// and each build error.
// Saving a library builds everything that uses it again; `rebuilt` names each one.
export async function saveScriptProject(id: string, project: ScriptProject): Promise<SavedProject> {
  const { data, response, error } = await client.PUT('/api/v{version}/code-scripts/{id}/project', {
    params: { path: { version: '1', id } },
    body: project,
  });
  const reason = (error as { message?: string | null } | undefined)?.message;

  return {
    ok: response.ok,
    message: response.ok
      ? ''
      : reason ?? response.statusText,
    errors: response.ok
      ? undefined
      : refusal('script project', error, response.status).buildErrors,
    rebuilt: data?.data?.rebuilt ?? [],
  };
}

// The channel's published libraries, so the editor types `@lib/<slug>` imports; null when they cannot load.
export async function fetchScriptLibraries(): Promise<ScriptLibrary[] | null> {
  const { data, response } = await client.GET('/api/v{version}/code-scripts/libraries', {
    params: { path: { version } },
  });

  return response.ok && Array.isArray(data?.data)
    ? data.data
    : null;
}

// The typed `NomNomz` declarations that make the editor complete and check the script. Null when they cannot load.
// Without an id they are the general script declarations, for a script that is not a channel's own yet.
export async function fetchScriptSdkTypes(id?: string): Promise<string | null> {
  const { data, response } = await client.GET('/api/v{version}/sdk/types.d.ts', {
    params: { path: { version: '1' }, query: { context: 'script', script: id } },
    parseAs: 'text',
  });

  return response.ok && typeof data === 'string'
    ? data
    : null;
}
