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

using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// Singleton in-memory registry of all active channel contexts.
/// Implements <see cref="IHostedService"/> to manage the background eviction timer.
/// </summary>
[RegisteredByHand]
public sealed class ChannelRegistry : IChannelRegistry, IHostedService
{
    private readonly ConcurrentDictionary<Guid, ChannelContext> _channels = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ChannelRegistry> _logger;
    private readonly TimeProvider _timeProvider;
    private Timer? _evictionTimer;

    // Eviction: remove channels that are offline AND have had no activity for 2 hours
    // Checked every 15 minutes
    private static readonly TimeSpan EvictionThreshold = TimeSpan.FromHours(2);
    private static readonly TimeSpan EvictionInterval = TimeSpan.FromMinutes(15);

    public ChannelRegistry(
        IServiceScopeFactory scopeFactory,
        ILogger<ChannelRegistry> logger,
        TimeProvider timeProvider
    )
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    // -------------------------------------------------------------------------
    // IHostedService
    // -------------------------------------------------------------------------

    public Task StartAsync(CancellationToken ct)
    {
        _evictionTimer = new(RunEviction, null, EvictionInterval, EvictionInterval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        _evictionTimer?.Dispose();
        return Task.CompletedTask;
    }

    // -------------------------------------------------------------------------
    // IChannelRegistry
    // -------------------------------------------------------------------------

    public int Count => _channels.Count;

    public async Task<ChannelContext> GetOrCreateAsync(
        Guid broadcasterId,
        string twitchChannelId,
        string channelName,
        CancellationToken ct = default
    )
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (_channels.TryGetValue(broadcasterId, out ChannelContext? existing))
        {
            existing.LastActivityAt = now;
            return existing;
        }

        ChannelContext ctx = new()
        {
            BroadcasterId = broadcasterId,
            TwitchChannelId = twitchChannelId,
            ChannelName = channelName,
            LoadedAt = now,
            LastActivityAt = now,
        };

        ctx.ConfigBroadcasterId = await ResolveConfigOwnerAsync(broadcasterId, ct);

        // Load commands + builtin toggles + channel-wide settings from DB
        await LoadCommandsAsync(ctx, ct);
        await LoadBuiltinTogglesAsync(ctx, ct);
        await LoadChannelSettingsAsync(ctx, ct);
        await LoadChatTriggersAsync(ctx, ct);
        await LoadSoundTriggersAsync(ctx, ct);
        await LoadActiveChatPollAsync(ctx, ct);
        await LoadModerationStandingsAsync(ctx, ct);

        _channels[broadcasterId] = ctx;
        _logger.LogInformation(
            "Registered channel {BroadcasterId} ({ChannelName})",
            broadcasterId,
            channelName
        );
        return ctx;
    }

    public ChannelContext? Get(Guid broadcasterId) =>
        _channels.TryGetValue(broadcasterId, out ChannelContext? ctx) ? ctx : null;

    public Task InvalidateCommandsAsync(Guid broadcasterId, CancellationToken ct = default) =>
        ReloadSharingAsync(
            broadcasterId,
            "commands",
            async ctx =>
            {
                ctx.Commands.Clear();
                await LoadCommandsAsync(ctx, ct);
            }
        );

    public Task InvalidateBuiltinsAsync(Guid broadcasterId, CancellationToken ct = default) =>
        ReloadSharingAsync(
            broadcasterId,
            "builtins",
            async ctx =>
            {
                ctx.DisabledBuiltins.Clear();
                ctx.BuiltinReplyOverrides.Clear();
                ctx.BuiltinTtsEnabled.Clear();
                ctx.BuiltinCooldownOverrides.Clear();
                ctx.BuiltinUserCooldownOverrides.Clear();
                ctx.BuiltinMinPermissionOverrides.Clear();
                await LoadBuiltinTogglesAsync(ctx, ct);
            }
        );

    public Task InvalidateChatTriggersAsync(Guid broadcasterId, CancellationToken ct = default) =>
        ReloadSharingAsync(
            broadcasterId,
            "chat triggers",
            async ctx =>
            {
                ctx.ChatTriggers.Clear();
                await LoadChatTriggersAsync(ctx, ct);
            }
        );

    // A config edit on the main channel reaches every platform presence that runs its config (D1).
    private async Task ReloadSharingAsync(
        Guid broadcasterId,
        string what,
        Func<ChannelContext, Task> reload
    )
    {
        foreach (ChannelContext ctx in _channels.Values)
        {
            if (ctx.BroadcasterId != broadcasterId && ctx.ConfigBroadcasterId != broadcasterId)
                continue;
            await reload(ctx);
            _logger.LogDebug(
                "Reloaded {What} for channel {BroadcasterId}",
                what,
                ctx.BroadcasterId
            );
        }
    }

    public Task InvalidateModerationStandingsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) =>
        ReloadSharingAsync(
            broadcasterId,
            "moderation standings",
            async ctx =>
            {
                ctx.ModerationStandings.Clear();
                await LoadModerationStandingsAsync(ctx, ct);
            }
        );

    public Task InvalidateSoundTriggersAsync(Guid broadcasterId, CancellationToken ct = default) =>
        ReloadSharingAsync(
            broadcasterId,
            "sound triggers",
            async ctx =>
            {
                ctx.SoundTriggers.Clear();
                await LoadSoundTriggersAsync(ctx, ct);
            }
        );

    public Task InvalidateSettingsAsync(Guid broadcasterId, CancellationToken ct = default) =>
        ReloadSharingAsync(broadcasterId, "settings", ctx => LoadChannelSettingsAsync(ctx, ct));

    public async Task RemoveAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        if (!_channels.TryRemove(broadcasterId, out ChannelContext? ctx))
            return;

        // Cancel all active pipelines before releasing the context
        foreach ((string executionId, CancellationTokenSource cts) in ctx.ActivePipelines)
        {
            try
            {
                await cts.CancelAsync();
                cts.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Error cancelling pipeline {ExecutionId} for channel {BroadcasterId}",
                    executionId,
                    broadcasterId
                );
            }
        }

        ctx.ActivePipelines.Clear();
        _logger.LogInformation("Unregistered channel {BroadcasterId}", broadcasterId);
    }

    public IReadOnlyCollection<ChannelContext> GetAll() => _channels.Values.ToList().AsReadOnly();

    public IReadOnlyCollection<ChannelContext> GetLiveChannels() =>
        _channels.Values.Where(c => c is { IsLive: true, HasLeft: false }).ToList().AsReadOnly();

    public void TouchMusicDemand(Guid broadcasterId, string connectionId)
    {
        if (_channels.TryGetValue(broadcasterId, out ChannelContext? ctx))
            ctx.MusicDemandConnections[connectionId] = 0;
    }

    public void ReleaseMusicDemand(Guid broadcasterId, string connectionId)
    {
        if (_channels.TryGetValue(broadcasterId, out ChannelContext? ctx))
            ctx.MusicDemandConnections.TryRemove(connectionId, out _);
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    private async Task LoadModerationStandingsAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<Domain.Moderation.Entities.ChannelModerationStanding> standings = await db
            .ChannelModerationStandings.Where(s => s.BroadcasterId == ctx.ConfigBroadcasterId)
            .ToListAsync(ct);
        foreach (Domain.Moderation.Entities.ChannelModerationStanding standing in standings)
            ctx.ModerationStandings[$"{standing.Provider}:{standing.UserId}"] = standing.Standing;
    }

    private async Task LoadActiveChatPollAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        Domain.Community.Entities.ChatPoll? open = await db.ChatPolls.FirstOrDefaultAsync(
            p =>
                p.BroadcasterId == ctx.BroadcasterId
                && p.Status == Domain.Community.Entities.ChatPollStatus.Open,
            ct
        );
        ctx.ActiveChatPoll = (open is null) switch
        {
            true => null,
            false => new CachedChatPoll
            {
                Id = open.Id,
                OptionCount = CountPollOptions(open.OptionsJson),
            },
        };
    }

    /// <summary>Options are a JSON string array; a malformed payload yields 0 (the poll can't be voted).</summary>
    private static int CountPollOptions(string optionsJson)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(optionsJson);
            return (doc.RootElement.ValueKind == JsonValueKind.Array) switch
            {
                true => doc.RootElement.GetArrayLength(),
                false => 0,
            };
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    private async Task LoadSoundTriggersAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // Only enabled clips that actually carry a trigger word enter the hot-path cache.
        var clips = await db
            .SoundClips.Where(c =>
                c.BroadcasterId == ctx.ConfigBroadcasterId && c.IsEnabled && c.TriggerWord != null
            )
            .Select(c => new
            {
                c.Id,
                c.TriggerWord,
                c.CooldownSeconds,
                c.MinPermissionLevel,
            })
            .ToListAsync(ct);

        foreach (var clip in clips)
        {
            // TriggerWord is stored already lower-cased; the dictionary's OrdinalIgnoreCase comparer makes the
            // lookup case-insensitive against whatever case the chatter typed.
            ctx.SoundTriggers[clip.TriggerWord!] = new()
            {
                ClipId = clip.Id,
                TriggerWord = clip.TriggerWord!,
                CooldownSeconds = clip.CooldownSeconds,
                MinPermissionLevel = clip.MinPermissionLevel,
            };
        }
    }

    private async Task LoadChatTriggersAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<Domain.Commands.Entities.ChatTrigger> triggers = await db
            .ChatTriggers.Include(t => t.Pipeline)
            .Where(t => t.BroadcasterId == ctx.ConfigBroadcasterId && t.IsEnabled)
            .ToListAsync(ct);

        Dictionary<Guid, List<Domain.Commands.Entities.PipelineStep>> triggerStepsByPipeline =
            await LoadStepsByPipelineAsync(
                db,
                ctx.BroadcasterId,
                triggers.Where(t => t.PipelineId.HasValue).Select(t => t.PipelineId!.Value),
                ct
            );

        foreach (Domain.Commands.Entities.ChatTrigger trigger in triggers)
        {
            System.Text.RegularExpressions.Regex? compiled = null;
            if (trigger.MatchType == Domain.Commands.Entities.ChatTriggerMatchType.Regex)
            {
                try
                {
                    // Compiled once per cache load; the hard timeout bounds any pathological pattern
                    // to milliseconds per message instead of a hot-path hang.
                    compiled = new(
                        trigger.Pattern,
                        trigger.CaseSensitive switch
                        {
                            true => System.Text.RegularExpressions.RegexOptions.None,
                            false => System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                        },
                        TimeSpan.FromMilliseconds(100)
                    );
                }
                catch (ArgumentException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Skipping chat trigger {TriggerId} with invalid regex for {BroadcasterId}",
                        trigger.Id,
                        ctx.BroadcasterId
                    );
                    continue;
                }
            }

            ctx.ChatTriggers[trigger.Id] = new()
            {
                Id = trigger.Id,
                Pattern = trigger.Pattern,
                CreatedAt = trigger.CreatedAt,
                MatchType = trigger.MatchType,
                CaseSensitive = trigger.CaseSensitive,
                Response = trigger.Response,
                ReplyDelivery = trigger.ReplyDelivery,
                // Live PipelineStep rows are the execution truth (PipelineGraphJson is only a build-time
                // performance cache that can drift from them — event-store.md's own "DB steps take
                // priority" precedent); only fall back to the cache when a pipeline has no split-out rows
                // at all (e.g. content untouched since an old-bot import).
                PipelineGraphJson =
                    trigger.PipelineId.HasValue
                    && triggerStepsByPipeline.TryGetValue(
                        trigger.PipelineId.Value,
                        out List<Domain.Commands.Entities.PipelineStep>? triggerSteps
                    )
                        ? Commands.PipelineGraphBuilder.BuildGraphJson(triggerSteps)
                        : trigger.Pipeline?.GraphJsonCache,
                // Carried alongside the graph JSON so the engine dispatches block-kind steps (if/switch/
                // loop/random_branch/try/detached_step) through its tree walker instead of its flat-only
                // fallback — mirrors PipelineId below for commands.
                PipelineId = trigger.PipelineId,
                // Only a command or action runs through the invoker; a pipeline binding keeps the graph path.
                Target = trigger.GetBindingTarget() switch
                {
                    { Kind: BindingTargetKind.Command or BindingTargetKind.Action } direct =>
                        direct,
                    _ => null,
                },
                CooldownSeconds = trigger.CooldownSeconds,
                MinPermissionLevel = trigger.MinPermissionLevel,
                CompiledRegex = compiled,
            };
        }
    }

    /// <summary>
    /// The command or action a command row runs directly, read through the one binding-target reader; null when
    /// the row runs a pipeline, a template or a script.
    /// </summary>
    private static BindingTarget? DirectTargetOf(Domain.Commands.Entities.Command columns) =>
        columns.GetBindingTarget() switch
        {
            { Kind: BindingTargetKind.Command or BindingTargetKind.Action } direct => direct,
            _ => null,
        };

    private async Task LoadCommandsAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // Anonymous projection (the one place house style allows `var`) carries BOTH response fields out of SQL;
        // the array is then normalised in memory because EF cannot build a conditional array in SQL.
        var rows = await db
            .Commands.Where(c =>
                c.BroadcasterId == ctx.ConfigBroadcasterId && c.IsEnabled && c.DeletedAt == null
            )
            .Select(c => new
            {
                c.Name,
                c.TemplateResponses,
                c.TemplateResponse,
                c.SpeakWithTts,
                c.ReplyDelivery,
                c.ReplyKind,
                c.CooldownSeconds,
                c.UserCooldownSeconds,
                c.MinPermissionLevel,
                c.Tier,
                c.CodeScriptId,
                // A command bound to a DISABLED pipeline caches no graph — the chat path's existing
                // "no executable graph" fallback (falls through to the builtin catalog / does nothing) is
                // reused rather than adding a second disabled-check on the hot path.
                PipelineGraphJson = c.Pipeline != null && c.Pipeline.IsEnabled
                    ? c.Pipeline.GraphJsonCache // expression tree
                    : null,
                PipelineId = c.Pipeline != null && c.Pipeline.IsEnabled ? c.PipelineId : null,
                PipelineName = c.Pipeline != null && c.Pipeline.IsEnabled ? c.Pipeline.Name : null,
                c.Aliases,
                c.PrefixMode,
                c.CustomPrefix,
                c.MatchMode,
                c.MatchPattern,
                c.TargetKind,
                c.TargetCommandId,
                c.TargetActionType,
                c.TargetActionParamsJson,
            })
            .ToListAsync(ct);

        Dictionary<Guid, List<Domain.Commands.Entities.PipelineStep>> commandStepsByPipeline =
            await LoadStepsByPipelineAsync(
                db,
                ctx.BroadcasterId,
                rows.Where(r => r.PipelineId.HasValue).Select(r => r.PipelineId!.Value),
                ct
            );

        List<CachedCommand> commands = new(rows.Count);
        foreach (var c in rows)
        {
            // Live PipelineStep rows are the execution truth (PipelineGraphJson is only a build-time
            // performance cache that can drift from them); only fall back to the cache when a pipeline has
            // no split-out rows at all (e.g. content untouched since an old-bot import).
            string? pipelineGraphJson =
                c.PipelineId.HasValue
                && commandStepsByPipeline.TryGetValue(
                    c.PipelineId.Value,
                    out List<Domain.Commands.Entities.PipelineStep>? commandSteps
                )
                    ? Commands.PipelineGraphBuilder.BuildGraphJson(commandSteps)
                    : c.PipelineGraphJson;

            System.Text.RegularExpressions.Regex? compiledRegex = null;
            if (c.MatchMode == "Regex" && !string.IsNullOrEmpty(c.MatchPattern))
            {
                try
                {
                    // Compiled once per cache load; the hard timeout bounds any pathological pattern
                    // to milliseconds per message instead of a hot-path hang. Mirrors the chat-trigger
                    // regex compile above — one policy, two surfaces.
                    compiledRegex = new(
                        c.MatchPattern,
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                        TimeSpan.FromMilliseconds(100)
                    );
                }
                catch (ArgumentException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Skipping regex match mode for command {Name} with invalid pattern for {BroadcasterId}",
                        c.Name,
                        ctx.BroadcasterId
                    );
                }
            }

            commands.Add(
                new()
                {
                    Name = c.Name,
                    TemplateResponses = NormalizeResponses(c.TemplateResponses, c.TemplateResponse),
                    SpeakWithTts = c.SpeakWithTts,
                    ReplyDelivery = c.ReplyDelivery,
                    ReplyKind = c.ReplyKind,
                    // Two windows, as the command form sets them: the global spam guard always, and a
                    // separate per-chatter window when the per-user switch is on.
                    GlobalCooldown = c.CooldownSeconds,
                    UserCooldown = c.UserCooldownSeconds,
                    MinPermissionLevel = c.MinPermissionLevel,
                    Tier = c.Tier,
                    CodeScriptId = c.CodeScriptId,
                    PipelineGraphJson = pipelineGraphJson,
                    // Carried alongside the graph JSON so the engine dispatches block-kind steps (if/switch/
                    // loop/random_branch/try/detached_step) through its tree walker instead of its flat-only
                    // fallback — a chat-triggered command reaching PipelineEngine without this behaves
                    // differently from the same pipeline run via the dashboard/automation API, which already
                    // pass PipelineId.
                    PipelineId = c.PipelineId,
                    PipelineName = c.PipelineName,
                    Aliases = [.. c.Aliases],
                    PrefixMode = c.PrefixMode,
                    CustomPrefix = c.CustomPrefix,
                    MatchMode = c.MatchMode,
                    CompiledRegex = compiledRegex,
                    Target = DirectTargetOf(
                        new()
                        {
                            TargetKind = c.TargetKind,
                            TargetCommandId = c.TargetCommandId,
                            TargetActionType = c.TargetActionType,
                            TargetActionParamsJson = c.TargetActionParamsJson,
                        }
                    ),
                }
            );
        }

        foreach (CachedCommand cmd in commands)
        {
            // ChatMessageHandler parses the trigger by stripping the leading '!' and lowercasing, so registry
            // keys must match that form — "sr" not "!sr". Strip here so any command stored with or without the
            // prefix resolves correctly from either direction.
            ctx.Commands[cmd.Name.TrimStart('!').ToLowerInvariant()] = cmd;
            foreach (string alias in cmd.Aliases)
                ctx.Commands[alias.TrimStart('!').ToLowerInvariant()] = cmd;
        }

        _logger.LogDebug(
            "Loaded {Count} commands for channel {BroadcasterId}",
            commands.Count,
            ctx.BroadcasterId
        );
    }

    /// <summary>Bulk-loads normalized <see cref="Domain.Commands.Entities.PipelineStep"/> rows (with their
    /// first condition) for every given pipeline id, grouped by pipeline — one query per cache load instead
    /// of one per command/trigger.</summary>
    private static async Task<
        Dictionary<Guid, List<Domain.Commands.Entities.PipelineStep>>
    > LoadStepsByPipelineAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IEnumerable<Guid> pipelineIds,
        CancellationToken ct
    )
    {
        List<Guid> ids = [.. pipelineIds.Distinct()];
        if (ids.Count == 0)
            return [];

        // The channel filter is explicit: a cache load runs outside any request tenant, so a foreign
        // pipeline id bound to this channel's command must never pull that channel's steps.
        List<Domain.Commands.Entities.PipelineStep> steps = await db
            .PipelineSteps.Where(s =>
                s.BroadcasterId == broadcasterId && ids.Contains(s.PipelineId)
            )
            .Include(s => s.Conditions)
            .OrderBy(s => s.Order)
            .ToListAsync(ct);

        return steps.GroupBy(s => s.PipelineId).ToDictionary(g => g.Key, g => g.ToList());
    }

    // A command authored as a single response persists it in the singular TemplateResponse (the plural array stays
    // empty); promote it into the array the chat path reads so a single-response command — e.g. one whose only
    // response carries a {list.pick.<name>} token — actually fires in chat instead of resolving to an empty message.
    // Mirrors the API execute path's singular fallback. Pure so it is unit-tested without a database.
    internal static string[] NormalizeResponses(
        IReadOnlyList<string>? responses,
        string? singular
    ) =>
        responses is { Count: > 0 } ? [.. responses]
        : string.IsNullOrEmpty(singular) ? []
        : [singular];

    private async Task LoadBuiltinTogglesAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // One pass over the channel's builtin rows (ApplyBuiltinRow). Anonymous projection forces `var`.
        var rows = await db
            .ChannelBuiltinCommands.Where(c => c.BroadcasterId == ctx.ConfigBroadcasterId)
            .Select(c => new
            {
                c.BuiltinKey,
                c.IsEnabled,
                c.OverridesJson,
            })
            .ToListAsync(ct);

        foreach (var row in rows)
            ApplyBuiltinRow(ctx, row.BuiltinKey, row.IsEnabled, row.OverridesJson);

        _logger.LogDebug(
            "Loaded {DisabledCount} disabled builtin(s), {OverrideCount} reply override(s), {TtsCount} speak-with-tts, {CooldownCount} cooldown and {FloorCount} permission override(s) for channel {BroadcasterId}",
            ctx.DisabledBuiltins.Count,
            ctx.BuiltinReplyOverrides.Count,
            ctx.BuiltinTtsEnabled.Count,
            ctx.BuiltinCooldownOverrides.Count,
            ctx.BuiltinMinPermissionOverrides.Count,
            ctx.BroadcasterId
        );
    }

    /// <summary>
    /// Projects one <c>ChannelBuiltinCommand</c> row onto the channel's runtime caches: a disabled key →
    /// <see cref="ChannelContext.DisabledBuiltins"/>; each per-slot reply →
    /// <see cref="ChannelContext.BuiltinReplyOverrides"/> (keyed by the reply group, so !unlurk's text lands under
    /// lurk); TTS, cooldown and permission floor → their own maps. Pure, so the row-to-runtime contract is
    /// unit-tested without a database.
    /// </summary>
    internal static void ApplyBuiltinRow(
        ChannelContext ctx,
        string builtinKey,
        bool isEnabled,
        string? overridesJson
    )
    {
        // Normalizes away the leading "!" some rows carry (DefaultCommandsSeeder once wrote bang-prefixed
        // keys) so the lookup always matches ChatMessageHandler's bare, lowercased parsed command name.
        string key = builtinKey.TrimStart('!').ToLowerInvariant();

        if (!isEnabled)
            ctx.DisabledBuiltins[key] = 0;

        BuiltinOverrides overrides = BuiltinOverridesJson.Read(key, overridesJson);

        string replyGroup = BuiltinResponseSlots.ReplyGroupFor(key);
        foreach (KeyValuePair<string, string> reply in overrides.Responses)
            ctx.BuiltinReplyOverrides[ChannelContext.BuiltinReplyKey(replyGroup, reply.Key)] =
                reply.Value;

        if (overrides.SpeakWithTts)
            ctx.BuiltinTtsEnabled[key] = 0;

        if (overrides.CooldownSeconds is { } cooldown)
            ctx.BuiltinCooldownOverrides[key] = cooldown;

        if (overrides.UserCooldownSeconds is { } userCooldown)
            ctx.BuiltinUserCooldownOverrides[key] = userCooldown;

        if (overrides.MinPermissionLevel is { } floor)
            ctx.BuiltinMinPermissionOverrides[key] = floor;
    }

    private async Task<Guid> ResolveConfigOwnerAsync(Guid broadcasterId, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
    }

    private async Task LoadChannelSettingsAsync(ChannelContext ctx, CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var settings = await db
            .Channels.Where(c => c.Id == ctx.ConfigBroadcasterId)
            .Select(c => new
            {
                c.Personality,
                c.CommandPrefix,
                c.KeepActiveWhileOffline,
                c.ViewerCasualFrom,
                c.ViewerRegularFrom,
                c.ViewerVeteranFrom,
                c.User.Timezone,
                c.Language,
            })
            .FirstOrDefaultAsync(ct);

        ctx.Personality = PersonalityTone.Normalize(settings?.Personality);
        // Guard against an empty/whitespace stored prefix (never expected past validation) so the hot path's
        // StartsWith check can never match every message.
        ctx.CommandPrefix = string.IsNullOrWhiteSpace(settings?.CommandPrefix) switch
        {
            true => "!",
            false => settings.CommandPrefix,
        };
        ctx.KeepActiveWhileOffline = settings?.KeepActiveWhileOffline ?? false;
        ctx.ViewerCasualFrom = settings?.ViewerCasualFrom ?? ViewerActivitySteps.DefaultCasualFrom;
        ctx.ViewerRegularFrom =
            settings?.ViewerRegularFrom ?? ViewerActivitySteps.DefaultRegularFrom;
        ctx.ViewerVeteranFrom =
            settings?.ViewerVeteranFrom ?? ViewerActivitySteps.DefaultVeteranFrom;
        ctx.Timezone = settings?.Timezone;
        ctx.Language = settings?.Language;
        await MainChannelNames.ApplyAsync(db, [ctx], ct);
        ctx.HasLeft = await ChannelOpenness.HasLeftAsync(db, ctx.BroadcasterId, ct);
    }

    private void RunEviction(object? state)
    {
        DateTimeOffset threshold = _timeProvider.GetUtcNow() - EvictionThreshold;
        List<ChannelContext> candidates =
        [
            .. _channels.Values.Where(c => !c.IsLive && c.LastActivityAt < threshold),
        ];

        foreach (ChannelContext ctx in candidates)
        {
            if (_channels.TryRemove(ctx.BroadcasterId, out _))
                _logger.LogInformation("Evicted idle channel {BroadcasterId}", ctx.BroadcasterId);
        }
    }
}
