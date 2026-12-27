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

namespace NomNomzBot.Application.Common.Models;

public static class Errors
{
    public static Result NotAuthenticated() =>
        Result.Failure("You must be logged in to perform this action.", "AUTH_REQUIRED");

    public static Result InsufficientPermission(string action) =>
        Result.Failure($"You do not have permission to {action}.", "FORBIDDEN");

    public static Result FeatureNotEnabled(string featureName) =>
        Result.Failure($"The {featureName} feature is not enabled.", "FEATURE_DISABLED");

    public static Result ScopeMissing(string scope, string feature) =>
        Result.Failure(
            $"The {feature} feature requires the '{scope}' permission.",
            "SCOPE_MISSING"
        );

    public static Result<T> NotFound<T>(string entityName, string identifier) =>
        Result.Failure<T>($"{entityName} '{identifier}' was not found.", "NOT_FOUND");

    public static Result ValidationFailed(string message) =>
        Result.Failure(message, "VALIDATION_FAILED");

    public static Result ValidationFailed(IDictionary<string, string[]> errors)
    {
        string message = string.Join(
            "; ",
            errors.SelectMany(e => e.Value.Select(v => $"{e.Key}: {v}"))
        );
        return Result.Failure(message, "VALIDATION_FAILED");
    }

    public static Result<T> UnknownSort<T>(string? sort, params string[] allowed) =>
        Result.Failure<T>(
            $"Unknown sort '{sort}'. Use one of: {string.Join(", ", allowed)}.",
            "VALIDATION_FAILED"
        );

    public static Result ExternalServiceUnavailable(string serviceName) =>
        Result.Failure(
            $"{serviceName} is temporarily unavailable.",
            "SERVICE_UNAVAILABLE",
            errorDetail: $"{serviceName} API returned an error or timed out"
        );

    public static Result TokenExpired(string serviceName) =>
        Result.Failure(
            $"Your {serviceName} connection has expired. Please reconnect.",
            "TOKEN_EXPIRED"
        );

    public static Result RateLimited(string action, TimeSpan retryAfter) =>
        Result.Failure(
            $"Too many requests. Please wait {retryAfter.TotalSeconds:F0} seconds.",
            "RATE_LIMITED"
        );

    public static Result AlreadyExists(string entityName, string identifier) =>
        Result.Failure($"A {entityName} named '{identifier}' already exists.", "ALREADY_EXISTS");

    /// <summary>A billing-tier quota refused the write (monetization-billing.md §3.3) — the plan caps this
    /// resource at <paramref name="limit"/>. Matches the metered path's <c>UsageQuotaExceededEvent</c> naming.</summary>
    public static Result QuotaExceeded(string what, long limit) =>
        Result.Failure(
            $"Your plan allows up to {limit} {what}. Upgrade your tier or remove one first.",
            "QUOTA_EXCEEDED"
        );

    /// <summary>The channel's plan does not include <paramref name="feature"/> at all; <paramref name="planName"/>
    /// is the first plan that does.</summary>
    public static Result PlanRequired(string feature, string planName) =>
        Result.Failure($"{feature} need the {planName} plan.", "PLAN_REQUIRED");

    public static Result ChannelNotFound(string channelId) =>
        Result.Failure(
            "Channel not found.",
            "CHANNEL_NOT_FOUND",
            errorDetail: $"No channel with ID {channelId}"
        );

    public static Result<T> ChannelNotFound<T>(string channelId) =>
        Result.Failure<T>(
            "Channel not found.",
            "CHANNEL_NOT_FOUND",
            errorDetail: $"No channel with ID {channelId}"
        );

    /// <summary>
    /// The channel was soft-deleted longer ago than the restore window allows. Distinct from "not found":
    /// the channel exists, and telling the operator the exact instant the window closed is the difference
    /// between a fixable mistake and a mystery.
    /// </summary>
    public static Result<T> ChannelRestoreWindowExpired<T>(DateTime permanentAfterUtc) =>
        Result.Failure<T>(
            "This channel can no longer be restored.",
            "CHANNEL_RESTORE_WINDOW_EXPIRED",
            errorDetail: FormattableString.Invariant(
                $"The time to restore it ended on {permanentAfterUtc:yyyy-MM-dd HH:mm} UTC."
            )
        );

    /// <summary>The account already has a channel, and it is deleted: restore it, do not make a second one.</summary>
    public static Result<T> ChannelDeleted<T>() =>
        Result.Failure<T>(
            "Your channel is deleted. Restore it to use it again.",
            "CHANNEL_DELETED"
        );

    /// <summary>The person signed in without the permissions a channel needs: start the streamer sign-in.</summary>
    public static Result<T> StreamerPermissionsNeeded<T>() =>
        Result.Failure<T>(
            "The bot needs your streamer permissions first.",
            "STREAMER_PERMISSIONS_NEEDED"
        );

    public static Result ChannelNotOnboarded(string channelId) =>
        Result.Failure("This channel has not completed setup.", "CHANNEL_NOT_ONBOARDED");
}
