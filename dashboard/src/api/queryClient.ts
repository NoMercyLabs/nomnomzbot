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

import { MutationObserver, QueryClient } from '@tanstack/vue-query';
import type {
  DefaultError,
  Mutation,
  MutationMeta,
  QueryExecuteOptions,
  QueryKey,
} from '@tanstack/vue-query';

import { askWhenPermissionMissing } from '@/composables/ownPermission';
import { toastError } from '@/composables/useActionToast';
import { i18n } from '@/i18n';
import { claimError, errorText, wasShown } from '@/lib/errors';

// A mutation that shows its own failure (a form line, its own toast) passes this as its `meta`, so the
// default message below stays silent and the person reads one message. A mutation with its own
// `onError` is skipped the same way.
export const selfHandledMutation = { handlesOwnError: true } as const satisfies MutationMeta;

// True for a mutation whose own `meta` or hook-level `onError` says the failure itself.
export function handlesOwnError(mutation: Mutation): boolean {
  return mutation.meta?.handlesOwnError === true || mutation.options.onError !== undefined;
}

const translate = (key: string): string => i18n.global.t(key);

// A call-site `mutate(vars, { onError })` lives in the observer, out of reach of the cache. Its
// handler claims the error when it runs; it does not run once the component is gone, so the toast does.
const observerMutate = MutationObserver.prototype.mutate;

MutationObserver.prototype.mutate = function mutate(
  this: MutationObserver,
  variables,
  callSiteOptions,
) {
  const onError = callSiteOptions?.onError;

  if (onError === undefined)
    return observerMutate.call(this, variables, callSiteOptions);

  return observerMutate.call(this, variables, {
    ...callSiteOptions,
    onError: (error, ...rest) => {
      claimError(error);

      return onError(error, ...rest);
    },
  });
};

// Cache first (V6): a page shows the last known data at once and refreshes it in the background.
export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      gcTime: 30 * 60_000,
      refetchOnWindowFocus: true,
    },
  },
});

// A failed action always says that it failed (UI-01): a mutation that fails and does not handle the
// failure itself shows the reason in a toast. The error event comes after the mutation's own
// callbacks and right before the rethrow, so every catch clause can claim the error before the timer.
queryClient.getMutationCache().subscribe((event) => {
  if (event.type !== 'updated' || event.action.type !== 'error') return;

  const { error } = event.action;

  // The person can solve this one: the permission dialog says so, and no toast joins it.
  if (askWhenPermissionMissing(error)) return;

  if (handlesOwnError(event.mutation)) return;

  setTimeout(() => {
    if (!wasShown(error)) {
      toastError(errorText(error, translate));
    }
  }, 0);
});

// The cached data of a query, fetched once when the cache holds none. A router guard reads data
// this way outside a component. `static` keeps cached data fresh, which is what the deprecated
// `ensureQueryData` did. A fetch is not retried unless the options set `retry`.
export function ensureQuery<
  TQueryFnData,
  TError = DefaultError,
  TData = TQueryFnData,
  TQueryKey extends QueryKey = QueryKey,
>(
  options: QueryExecuteOptions<TQueryFnData, TError, TData, TQueryFnData, TQueryKey>,
): Promise<TData> {
  return queryClient.query({ ...options, staleTime: 'static' });
}
