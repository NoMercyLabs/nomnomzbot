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

import { MutationCache, MutationObserver, QueryClient } from '@tanstack/vue-query';
import type {
  DefaultError,
  MutationMeta,
  QueryExecuteOptions,
  QueryKey,
} from '@tanstack/vue-query';

import { toastError } from '@/composables/useActionToast';
import { i18n } from '@/i18n';
import { errorText, wasShown } from '@/lib/errors';

// A mutation that shows its own failure (a form line, its own toast) passes this as its `meta`, so the
// default message below stays silent and the person reads one message. A mutation with its own
// `onError` is skipped the same way.
export const selfHandledMutation = { handlesOwnError: true } as const satisfies MutationMeta;

const translate = (key: string): string => i18n.global.t(key);

// A call-site `mutate(vars, { onError })` lives in the observer, out of reach of the cache's
// handler. This marks the one mutation such a call builds as self-handled, then puts the options back.
const observerMutate = MutationObserver.prototype.mutate;

MutationObserver.prototype.mutate = function mutate(
  this: MutationObserver,
  variables,
  callSiteOptions,
) {
  if (callSiteOptions?.onError === undefined)
    return observerMutate.call(this, variables, callSiteOptions);

  const original = this.options;

  this.options = { ...original, meta: { ...original.meta, ...selfHandledMutation } };

  try {
    return observerMutate.call(this, variables, callSiteOptions);
  } finally {
    this.options = original;
  }
};

// Cache first (V6): a page shows the last known data at once and refreshes it in the background.
export const queryClient = new QueryClient({
  // A failed action always says that it failed (UI-01): a mutation that fails and does not handle
  // the failure itself shows the reason in a toast.
  mutationCache: new MutationCache({
    onError: (error, _variables, _context, mutation) => {
      if (mutation.meta?.handlesOwnError === true || mutation.options.onError !== undefined) return;

      // A catch clause that shows the error itself (errorText) runs before this timer fires.
      setTimeout(() => {
        if (!wasShown(error)) {
          toastError(errorText(error, translate));
        }
      }, 0);
    },
  }),
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      gcTime: 30 * 60_000,
      refetchOnWindowFocus: true,
    },
  },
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
