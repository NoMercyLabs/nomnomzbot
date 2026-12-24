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

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>
/// The cause of a failed action as the reader understands it. The dashboard holds one plain sentence with a next
/// step for each value; the machine code and the raw error text never leave the server.
/// </summary>
public static class ActionFailureCause
{
    public const string NoDevice = "no_device";
    public const string PlayerState = "player_state";
    public const string NotConnected = "not_connected";
    public const string Unsupported = "unsupported";
    public const string Permission = "permission";
    public const string Premium = "premium";
    public const string RateLimited = "rate_limited";
    public const string Timeout = "timeout";
    public const string Unreachable = "unreachable";
    public const string NotFound = "not_found";
    public const string Settings = "settings";
    public const string OverlayClosed = "overlay_closed";
    public const string PipelineOnly = "pipeline_only";
    public const string Unknown = "unknown";

    public static string FromCode(string code) =>
        code switch
        {
            "NO_ACTIVE_DEVICE" => NoDevice,
            "INVALID_STATE" => PlayerState,
            "PROVIDER_NOT_CONNECTED"
            or "DISCORD_NOT_CONNECTED"
            or "VTS_NOT_CONNECTED"
            or "NOT_CONNECTED"
            or "no_token" => NotConnected,
            "CAPABILITY_UNSUPPORTED" => Unsupported,
            "missing_scope"
            or "MISSING_SCOPE"
            or "FORBIDDEN"
            or "forbidden"
            or "unauthorized"
            or "TOKEN_EXPIRED"
            or "TOKEN_REVOKED" => Permission,
            "PREMIUM_REQUIRED" => Premium,
            "rate_limited" or "RATE_LIMITED" => RateLimited,
            "TIMED_OUT" => Timeout,
            "transport" or "SERVICE_UNAVAILABLE" => Unreachable,
            "not_found" or "NOT_FOUND" => NotFound,
            "VALIDATION_FAILED" => Settings,
            "WIDGET_NOT_OPEN" or "OVERLAY_NOT_CONNECTED" => OverlayClosed,
            "PIPELINE_ONLY" => PipelineOnly,
            _ => Unknown,
        };
}
