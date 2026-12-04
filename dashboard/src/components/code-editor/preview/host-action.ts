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

// The one action a preview really runs (speech) goes to the host; its answer goes back down to the frame by
// request id. Like live, the host only makes the clip: the widget decides which clip plays, and when. The
// codes match the bridge (useEditorBridge previewAction), so both editors answer alike.
import type { PreviewActionRequest, PreviewActionResult } from '@/composables/useEditorBridge';
import type { HostActionMessage } from './preview-sdk';

export type HostAction = (request: PreviewActionRequest) => Promise<PreviewActionResult>;

function failure(errorCode: string, error: string | null): PreviewActionResult {
  return {
    success: false,
    output: null,
    error,
    errorCode,
    variables: {},
  };
}

export async function runHostAction(
  entry: HostActionMessage,
  action: HostAction | undefined,
): Promise<PreviewActionResult> {
  if (!action)
    return failure('PREVIEW_ACTION_UNAVAILABLE', null);

  const request = {
    requestId: entry.requestId,
    actionType: entry.actionType,
    params: entry.params,
    variables: entry.variables,
  } as const satisfies PreviewActionRequest;

  try {
    return await action(request);
  } catch (error) {
    return failure('PREVIEW_ACTION_FAILED', error instanceof Error
      ? error.message
      : String(error));
  }
}

/** The answer as the SDK stub reads it: a plain object (structured clone), never a reactive proxy. */
export function hostActionReply(requestId: string, result: PreviewActionResult) {
  return {
    __nnzPreviewActionResult: {
      requestId,
      success: result.success,
      output: result.output,
      error: result.error,
      errorCode: result.errorCode,
      variables: { ...result.variables },
    },
  } as const;
}
