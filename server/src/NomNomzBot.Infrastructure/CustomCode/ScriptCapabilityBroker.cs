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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Platform.Services;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// Per-tenant capability grant assembly (custom-code.md §3.2, catalogue §6.2). Deny-by-default: a script gets only
/// the capabilities it declared, each validated against the catalogue (must exist, must not be <c>critical</c>, its
/// gating feature must be enabled for the channel). Any disallowed declared capability fails the whole grant
/// FORBIDDEN — fail-closed.
///
/// The gate is the per-channel <b>Custom Code</b> feature toggle (<see cref="IFeatureService"/>) — the one an
/// owner flips on in Settings → Features. It is NOT a platform rollout <c>FeatureFlag</c>: gating on that
/// (never-seeded) flag left the toggle inert and every script denied at run time regardless of the switch.
/// </summary>
public sealed class ScriptCapabilityBroker(
    IFeatureService features,
    IServiceProvider? services = null
) : IScriptCapabilityBroker
{
    private const string FeatureGate = "custom_code";

    // The §6.2 host-call surface. low/tos only — no `critical` capability is ever exposed to run_code.
    private static readonly ScriptCapabilityDescriptor[] CatalogEntries =
    [
        new("user.get", "low", FeatureGate, SideEffecting: false),
        // Public Twitch profile for a login the channel DB may never have seen (Helix Get Users, app token; 3 per run).
        new("user.lookup", "low", FeatureGate, SideEffecting: false),
        new("chat.send", "tos", FeatureGate, SideEffecting: true),
        new("chat.reply", "tos", FeatureGate, SideEffecting: true),
        new("music.queue", "tos", FeatureGate, SideEffecting: true),
        new("music.nowPlaying", "low", FeatureGate, SideEffecting: false),
        new("economy.read", "low", FeatureGate, SideEffecting: false),
        new("http.fetch", "tos", FeatureGate, SideEffecting: true),
        // Per-channel bounded script KV store (64 KB values, 200 keys/channel) — no external surface.
        new("storage.get", "low", FeatureGate, SideEffecting: false),
        new("storage.set", "low", FeatureGate, SideEffecting: true),
        new("storage.delete", "low", FeatureGate, SideEffecting: true),
        new("storage.list", "low", FeatureGate, SideEffecting: false),
        // Routed through the gated TTS dispatcher (channel enable + caps + censor run host-side).
        new("tts.speak", "low", FeatureGate, SideEffecting: true),
        // Several voice segments as ONE audio clip through the same gated dispatcher (one call, up to 20 parts).
        new("tts.speakSequence", "low", FeatureGate, SideEffecting: true),
        // Pushes an event to one of THIS channel's enabled widgets (overlay-only; no Twitch surface).
        new("widget.emit", "low", FeatureGate, SideEffecting: true),
        // Channel-point reward read + patch; update mutates the reward on Twitch via Helix → tos tier.
        new("reward.get", "low", FeatureGate, SideEffecting: false),
        new("reward.update", "tos", FeatureGate, SideEffecting: true),
        // Per-viewer M.1 analytics snapshot (same profile source the {viewer.*} template stats read).
        new("stats.viewer", "low", FeatureGate, SideEffecting: false),
        // Any metrics of one stream of this channel, by key (the stream-stats family); read-only.
        new("stats.stream", "low", FeatureGate, SideEffecting: false),
        // Renders a template through the one resolver for THIS channel (NomNomz.template.render); text out, no write.
        new("template.render", "low", FeatureGate, SideEffecting: false),
        // Per-viewer TTS voice assignment (the !voice self-service surface) — set validates against the
        // voice catalogue and stays tenant-scoped; side-effecting low, no Twitch surface.
        new("tts.voice.get", "low", FeatureGate, SideEffecting: false),
        new("tts.voice.set", "low", FeatureGate, SideEffecting: true),
        // Reads the voice catalogue (at most 100 voices per call); no write, no Twitch surface.
        new("tts.voice.list", "low", FeatureGate, SideEffecting: false),
        // Schedules a saved pipeline to run once after a delay (the deferred-execution primitive — e.g. a
        // voice-swap script scheduling its own revert). Persists a task; no external/Twitch surface → low tier.
        new("schedule.pipeline", "low", FeatureGate, SideEffecting: true),
    ];

    // Powers that never did anything (bot.getVar, bot.setVar and bot.args do the work without a grant). They are
    // gone from the catalog, but a saved script that still declares one must keep running.
    private static readonly string[] RetiredKeys = ["vars.read", "vars.write", "args.get"];

    internal static bool IsRetired(string key) => RetiredKeys.Contains(key, StringComparer.Ordinal);

    private static ScriptCapabilityDescriptor? RetiredGate(string key) =>
        IsRetired(key) ? new(key, "low", FeatureGate, SideEffecting: false) : null;

    // One gate per registered pipeline action type ("actions.invoke:<type>"): a script runs only the action
    // types it names. The action runs as the channel owner through the owner's IAM (the widget invoke path), so
    // the tier is tos like every capability that acts on the channel's behalf. The actions are resolved per
    // call: run_code is an action whose runner needs this broker, so injecting them is a DI cycle.
    private ScriptCapabilityDescriptor? ActionGate(string key) =>
        ScriptActionInvoker.ActionTypeOf(key) is { } actionType
        && (services?.GetServices<ICommandAction>() ?? []).Any(a =>
            string.Equals(a.ActionType, actionType, StringComparison.Ordinal)
        )
            ? new(key, "tos", FeatureGate, SideEffecting: true)
            : null;

    public IReadOnlyList<ScriptCapabilityDescriptor> Catalog => CatalogEntries;

    public async Task<Result<ScriptCapabilityGrant>> BuildGrantAsync(
        Guid broadcasterId,
        IReadOnlyList<string> declaredCapabilities,
        CancellationToken cancellationToken = default
    )
    {
        // Checked before the list: a script that declares no capability still must not run with Custom Code off.
        if (
            !await features.IsFeatureEnabledAsync(
                broadcasterId.ToString(),
                FeatureGate,
                cancellationToken
            )
        )
            return Result.Failure<ScriptCapabilityGrant>(
                "Custom Code is switched off for this channel.",
                "FORBIDDEN"
            );

        List<ScriptCapabilityDescriptor> granted = [];
        foreach (string key in declaredCapabilities.Distinct(StringComparer.Ordinal))
        {
            ScriptCapabilityDescriptor? descriptor =
                CatalogEntries.FirstOrDefault(c => c.Key == key)
                ?? ActionGate(key)
                ?? RetiredGate(key);
            if (descriptor is null)
                return Result.Failure<ScriptCapabilityGrant>(
                    $"Unknown capability: {key}.",
                    "FORBIDDEN"
                );
            if (descriptor.FloorTier == "critical")
                return Result.Failure<ScriptCapabilityGrant>(
                    $"Capability not permitted in scripts: {key}.",
                    "FORBIDDEN"
                );
            granted.Add(descriptor);
        }
        return Result.Success(new ScriptCapabilityGrant(broadcasterId, granted));
    }
}
