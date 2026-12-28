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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.AutomationApi.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;
using MusicPlaylistDto = NomNomzBot.Application.Music.Services.MusicPlaylistDto;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.AutomationApi;

/// <summary>
/// The data-plane command surface (automation-api.md §3/§4.1/D5). Order of gates on every call:
/// scope → (invoke) allowlist → per-token rate limit — a rejected call performs no side effect and a
/// rate-limit denial carries the retry-after hint for the 429. An invoked target runs once, on a fresh
/// DI scope in the background, attributed to the token name, with a minted correlation id the caller
/// gets back and the pipeline sees as <c>{{automation.correlation_id}}</c>. A caller may ask to wait a
/// few seconds for how it ended.
/// </summary>
public class AutomationCommandService : IAutomationCommandService
{
    private const string MusicControlActionKey = "music:control:write";
    private const int InvokePerMinute = 60;
    private const int ChatPerMinute = 20;
    private const int ReadsPerMinute = 120;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OutcomeWait = TimeSpan.FromSeconds(5);

    private readonly IApplicationDbContext _db;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IRateLimiterPartitionStore _rateLimiter;
    private readonly IChatProvider _chat;
    private readonly ITwitchWhispersApi _whispers;
    private readonly IChannelTwitchBotResolver _bots;
    private readonly IMusicService _music;
    private readonly IMusicProviderManageApi _musicManageApi;
    private readonly AutomationStepAccess _steps;
    private readonly IObsControlService _obs;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AutomationCommandService> _logger;
    private readonly DetachedWork _detached;

    public AutomationCommandService(
        IApplicationDbContext db,
        IServiceScopeFactory scopeFactory,
        IRateLimiterPartitionStore rateLimiter,
        IChatProvider chat,
        ITwitchWhispersApi whispers,
        IChannelTwitchBotResolver bots,
        IMusicService music,
        IMusicProviderManageApi musicManageApi,
        AutomationStepAccess steps,
        IObsControlService obs,
        IOutboundSanctionAccessor sanctions,
        TimeProvider timeProvider,
        DetachedWork detached,
        ILogger<AutomationCommandService> logger
    )
    {
        _detached = detached;
        _db = db;
        _scopeFactory = scopeFactory;
        _rateLimiter = rateLimiter;
        _chat = chat;
        _whispers = whispers;
        _bots = bots;
        _music = music;
        _musicManageApi = musicManageApi;
        _steps = steps;
        _obs = obs;
        _sanctions = sanctions;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<AutomationInvokeResult>> InvokePipelineAsync(
        AutomationPrincipal principal,
        AutomationInvokeRequest request,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("invoke"))
            return Forbidden<AutomationInvokeResult>("invoke");

        Result<ResolvedTarget> resolved = await ResolveTargetAsync(principal, request, ct);
        if (resolved.IsFailure)
            return Result.Failure<AutomationInvokeResult>(
                resolved.ErrorMessage!,
                resolved.ErrorCode!,
                resolved.ErrorDetail
            );

        BindingTarget target = resolved.Value.Target;
        Guid? creatorUserId = await AutomationKeyMaker.FindAsync(_db, principal, ct);
        Result allowed = await CheckAllowedAsync(principal, target, creatorUserId, ct);
        if (allowed.IsFailure)
            return allowed.ToTyped<AutomationInvokeResult>();
        bool needsMusicControl = await NeedsMusicControlAsync(resolved.Value, ct);
        if (
            needsMusicControl
            && !await CreatorHoldsAsync(MusicControlActionKey, creatorUserId, principal, ct)
        )
            return Result.Failure<AutomationInvokeResult>(
                "This pipeline contains music-control steps and the token's creator no longer holds 'music:control:write'.",
                "FORBIDDEN"
            );
        if (
            await NeedsBroadcastAsync(resolved.Value, request, ct)
            && !await CreatorHoldsAsync(
                ObsBroadcastRequests.ActionKey,
                creatorUserId,
                principal,
                ct
            )
        )
            return Result.Failure<AutomationInvokeResult>(
                $"This can start or stop the stream or a recording, and the token's creator does not hold '{ObsBroadcastRequests.ActionKey}'.",
                "FORBIDDEN"
            );
        OutboundSanction sanction = SanctionFor(target, needsMusicControl, creatorUserId);

        Result<Dictionary<string, string>> boundInputs = PipelineInputs.Bind(
            PipelineInputs.Parse(resolved.Value.Pipeline?.ParameterNamesJson),
            request.Inputs
        );
        if (boundInputs.IsFailure)
            return Result.Failure<AutomationInvokeResult>(
                boundInputs.ErrorMessage!,
                boundInputs.ErrorCode!
            );

        Result limited = await AcquireAsync(principal, "invoke", InvokePerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<AutomationInvokeResult>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Guid correlationId = Guid.CreateVersion7();
        Dictionary<string, string> variables = BuildRunVariables(
            request,
            correlationId,
            boundInputs.Value
        );

        // A command or pipeline run is attributed to the token (broadcaster role); a Stream Deck action runs as the
        // channel's system invoker.
        bool isAction = target.Kind == BindingTargetKind.Action;
        InvocationContext context = new(
            UserId: isAction ? null : principal.TokenId.ToString(),
            DisplayName: principal.TokenName,
            Args: request.Args is { Count: > 0 } args ? string.Join(' ', args) : "",
            TriggerSource: "automation",
            EffectiveRole: isAction ? null : "broadcaster",
            Variables: variables
        );
        Guid broadcasterId = principal.BroadcasterId;

        // The run never gets the request's token: a caller that leaves or stops waiting does not stop it (D5).
        // A stop of the bot waits for it, and cancels it only when it outlasts the drain limit.
        TaskCompletionSource<RunReport> run = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        _ = _detached.Run(async stopping =>
            run.SetResult(
                await RunTargetAsync(
                    broadcasterId,
                    target,
                    context,
                    sanction,
                    correlationId,
                    stopping
                )
            )
        );
        RunReport? report = request.WaitForOutcome switch
        {
            true => await WaitForReportAsync(run.Task, ct),
            false => null,
        };

        return Result.Success(
            new AutomationInvokeResult(
                target.Kind == BindingTargetKind.Pipeline ? resolved.Value.Pipeline?.Id : null,
                correlationId,
                Accepted: true,
                target.Kind.ToString().ToLowerInvariant(),
                target.Kind switch
                {
                    BindingTargetKind.Action => target.ActionType,
                    _ => OwnedIdCodec.ToWire(target.Id),
                },
                report?.Outcome,
                report?.Reason
            )
        );
    }

    /// <summary>How a run ended; the reason is set only when it failed.</summary>
    private sealed record RunReport(string Outcome, string? Reason = null)
    {
        public static RunReport Failed(string? reason) =>
            new(AutomationRunOutcomes.Failed, reason ?? "The run failed.");
    }

    /// <summary>Runs the target once, on a scope of its own. Never throws: a crash is logged and reported.</summary>
    private async Task<RunReport> RunTargetAsync(
        Guid broadcasterId,
        BindingTarget target,
        InvocationContext context,
        OutboundSanction sanction,
        Guid correlationId,
        CancellationToken stopping
    )
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();

            // The run starts on a fresh task, outside the request, so the ambient sanction does not
            // reach it: claim the one this invoke already earned (its gate) before any write.
            using IDisposable claimed = _sanctions.Begin(sanction);
            ICommandInvoker invoker = scope.ServiceProvider.GetRequiredService<ICommandInvoker>();
            Result<InvocationOutcome> outcome = await invoker.InvokeAsync(
                broadcasterId,
                target,
                context,
                stopping
            );
            if (outcome.IsSuccess)
                return ReportOf(outcome.Value);

            _logger.LogWarning(
                "Automation-invoked {Kind} target {Target} was refused for {Channel} (correlation {Correlation}): {Error}",
                target.Kind,
                target.Id ?? target.ActionType,
                broadcasterId,
                correlationId,
                outcome.ErrorMessage
            );
            return RunReport.Failed(outcome.ErrorMessage);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Automation-invoked {Kind} target {Target} failed for {Channel} (correlation {Correlation}).",
                target.Kind,
                target.Id ?? target.ActionType,
                broadcasterId,
                correlationId
            );
            return RunReport.Failed("Something went wrong in the bot while this ran.");
        }
    }

    private static RunReport ReportOf(InvocationOutcome outcome) =>
        outcome switch
        {
            { Succeeded: false } => RunReport.Failed(outcome.Error),
            { Refused: true } => RunReport.Failed(outcome.Output),
            _ => new(AutomationRunOutcomes.Done),
        };

    private async Task<RunReport> WaitForReportAsync(Task<RunReport> run, CancellationToken ct)
    {
        try
        {
            return await run.WaitAsync(OutcomeWait, _timeProvider, ct);
        }
        catch (TimeoutException)
        {
            return new(AutomationRunOutcomes.Running);
        }
    }

    public async Task<Result<IReadOnlyList<PipelineActionDescriptorDto>>> ListStepsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<PipelineActionDescriptorDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return limited.ToTyped<IReadOnlyList<PipelineActionDescriptorDto>>();
        if (!principal.Scopes.Contains("invoke"))
            return Result.Success<IReadOnlyList<PipelineActionDescriptorDto>>([]);

        List<ICommandAction> allowed =
        [
            .. _steps
                .All()
                .Where(action =>
                    principal.Allows(new(BindingTargetKind.Action, ActionType: action.ActionType))
                ),
        ];
        IReadOnlySet<string> runnable = await RunnableNowAsync(
            principal,
            [.. allowed.Select(action => action.ActionType)],
            ct
        );
        return Result.Success(
            PipelineActionCatalogue.Describe(
                allowed.Where(action => runnable.Contains(action.ActionType))
            )
        );
    }

    /// <summary>The steps a press would get past the same checks as <see cref="InvokePipelineAsync"/>.</summary>
    private async Task<IReadOnlySet<string>> RunnableNowAsync(
        AutomationPrincipal principal,
        IReadOnlyCollection<string> steps,
        CancellationToken ct
    )
    {
        Guid? creator = await AutomationKeyMaker.FindAsync(_db, principal, ct);
        bool music = await CreatorHoldsAsync(MusicControlActionKey, creator, principal, ct);
        bool broadcast = await CreatorHoldsAsync(
            ObsBroadcastRequests.ActionKey,
            creator,
            principal,
            ct
        );
        List<string> open =
        [
            .. steps
                .Where(step => music || !IsMusicStep(step))
                .Where(step =>
                    broadcast
                    || !ObsBroadcastSteps.AlwaysTypes.Contains(
                        step,
                        StringComparer.OrdinalIgnoreCase
                    )
                ),
        ];
        return principal.AllowedSteps switch
        {
            null => open.ToHashSet(StringComparer.OrdinalIgnoreCase),
            _ => await _steps.RunnableAsync(principal.BroadcasterId, creator, open, ct),
        };
    }

    /// <summary>
    /// What the key itself allows and, for a key with picked steps, what its maker may still run. A key without a
    /// list has no check on its maker here: it keeps the reach it always had.
    /// </summary>
    private async Task<Result> CheckAllowedAsync(
        AutomationPrincipal principal,
        BindingTarget target,
        Guid? creatorUserId,
        CancellationToken ct
    )
    {
        string? pickedStep = (principal.AllowedSteps, target.Kind) switch
        {
            ({ }, BindingTargetKind.Action) => target.ActionType,
            _ => null,
        };
        if (!principal.Allows(target))
            return Result.Failure(
                pickedStep switch
                {
                    null => "This token is not allowed to invoke that target.",
                    _ =>
                        $"This key may not run the step '{pickedStep}'. Add the step to the key on the API devices page.",
                },
                "FORBIDDEN"
            );
        if (pickedStep is null)
            return Result.Success();

        IReadOnlySet<string> runnable = await _steps.RunnableAsync(
            principal.BroadcasterId,
            creatorUserId,
            [pickedStep],
            ct
        );
        return runnable.Contains(pickedStep) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"The person who made this key may no longer run the step '{pickedStep}'. Ask the streamer to make a new key.",
                "FORBIDDEN"
            ),
        };
    }

    // A key without picked steps finds only the Stream Deck families by name, as before.
    private BindingTarget? FindActionTarget(
        AutomationPrincipal principal,
        AutomationInvokeRequest request
    )
    {
        if (request.PipelineName is not { } name || string.IsNullOrWhiteSpace(name))
            return null;
        if (principal.AllowedSteps is null && !StreamDeckActions.IsStreamDeckAction(name))
            return null;

        ICommandAction? action = _steps
            .All()
            .FirstOrDefault(a => string.Equals(a.ActionType, name, StringComparison.Ordinal));
        return action is null ? null : StreamDeckActions.TargetFor(action, request.Variables);
    }

    private static bool IsMusicStep(string actionType) =>
        actionType.StartsWith(StreamDeckActions.MusicPrefix, StringComparison.Ordinal);

    private static Dictionary<string, string> BuildRunVariables(
        AutomationInvokeRequest request,
        Guid correlationId,
        IReadOnlyDictionary<string, string> inputs
    )
    {
        Dictionary<string, string> variables = (request.Variables is null) switch
        {
            true => new(),
            false => new Dictionary<string, string>(request.Variables),
        };
        variables["automation.correlation_id"] = OwnedIdCodec.Encode(correlationId);
        foreach ((string name, string value) in inputs)
            variables[name] = value;
        return variables;
    }

    public async Task<Result<IReadOnlyList<AutomationPipelineRef>>> ListPipelinesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationPipelineRef>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationPipelineRef>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        List<PipelineEntity> pipelines = await _db.PipelinesOf(
                await OwnerChannelsAsync(principal, ct)
            )
            .Where(p => p.IsEnabled)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
        IReadOnlyList<AutomationPipelineRef> refs =
        [
            .. pipelines
                .Where(p =>
                    principal.Allows(new BindingTarget(BindingTargetKind.Pipeline, p.Id.ToString()))
                )
                .Select(p => new AutomationPipelineRef(p.Id, p.Name)
                {
                    Inputs = PipelineInputs.Parse(p.ParameterNamesJson),
                }),
        ];
        return Result.Success(refs);
    }

    public async Task<Result<IReadOnlyList<AutomationCommandRef>>> ListCommandsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationCommandRef>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationCommandRef>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        List<AutomationCommandRef> commands = await _db.CommandsOf(
                await OwnerChannelsAsync(principal, ct)
            )
            .Where(c => c.IsEnabled)
            .OrderBy(c => c.Name)
            .Select(c => new AutomationCommandRef(c.Name, c.Aliases))
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<AutomationCommandRef>>(commands);
    }

    public async Task<Result<AutomationInfo>> GetInfoAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<AutomationInfo>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<AutomationInfo>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == principal.BroadcasterId,
            ct
        );
        if (channel is null)
            return Errors.NotFound<AutomationInfo>("Channel", principal.BroadcasterId.ToString());
        return Result.Success(
            new AutomationInfo(
                channel.Id,
                channel.Name,
                channel.Provider,
                ApiVersion: AutomationApiVersion.Current
            )
        );
    }

    public async Task<Result> SendChatAsync(
        AutomationPrincipal principal,
        AutomationChatRequest request,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("chat"))
            return Result.Failure("This token lacks the 'chat' scope.", "FORBIDDEN");
        if (string.IsNullOrWhiteSpace(request.Text))
            return Errors.ValidationFailed("Nothing to send.");

        Result limited = await AcquireAsync(principal, "chat", ChatPerMinute, ct);
        if (limited.IsFailure)
            return limited;

        if (request.WhisperToTwitchUserId is { } whisperTo)
            return await WhisperAsBotAsync(principal.BroadcasterId, whisperTo, request.Text, ct);

        if (request.ReplyToMessageId is { } replyTo)
        {
            bool replySent = await _chat.SendReplyAsync(
                principal.BroadcasterId,
                replyTo,
                request.Text,
                ct
            );
            return replySent switch
            {
                true => Result.Success(),
                false => Result.Failure("The chat reply could not be sent.", "SERVICE_UNAVAILABLE"),
            };
        }

        bool sent = await _chat.SendMessageAsync(principal.BroadcasterId, request.Text, ct);
        return sent switch
        {
            true => Result.Success(),
            false => Result.Failure("The chat message could not be sent.", "SERVICE_UNAVAILABLE"),
        };
    }

    // The channel's bot whispers. Without one, the streamer's own account is the bot's voice.
    private async Task<Result> WhisperAsBotAsync(
        Guid broadcasterId,
        string toTwitchUserId,
        string message,
        CancellationToken ct
    )
    {
        using IDisposable claimed = _sanctions.Begin(
            OutboundSanction.ChannelConfiguration("automation-whisper")
        );
        ChannelTwitchBot? bot = await _bots.ResolveAsync(broadcasterId, ct);
        return bot switch
        {
            null => await _whispers.SendWhisperAsync(broadcasterId, toTwitchUserId, message, ct),
            { IsOwn: true } => await _whispers.SendAsOwnBotAsync(
                broadcasterId,
                bot.TwitchUserId,
                toTwitchUserId,
                message,
                ct
            ),
            _ => await _whispers.SendAsBotAsync(
                broadcasterId,
                bot.TwitchUserId,
                toTwitchUserId,
                message,
                ct
            ),
        };
    }

    public async Task<Result<AutomationNowPlayingDto>> GetNowPlayingAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<AutomationNowPlayingDto>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<AutomationNowPlayingDto>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        string? provider = await _music.GetActiveProviderKeyAsync(
            principal.BroadcasterId.ToString(),
            ct
        );
        if (provider is null)
            return Result.Failure<AutomationNowPlayingDto>(
                "no active music provider",
                "CAPABILITY_UNSUPPORTED"
            );

        NowPlaying? nowPlaying = await _music.GetNowPlayingAsync(
            principal.BroadcasterId.ToString(),
            ct
        );
        if (nowPlaying is null)
            return Result.Failure<AutomationNowPlayingDto>(
                "nothing is currently playing",
                "CAPABILITY_UNSUPPORTED"
            );

        AutomationNowPlayingDto dto = await MusicAutomationProjection.ToNowPlayingAsync(
            nowPlaying,
            provider,
            principal.BroadcasterId,
            _musicManageApi,
            _timeProvider,
            ct
        );
        return Result.Success(dto);
    }

    public async Task<Result<IReadOnlyList<AutomationDeviceDto>>> GetDevicesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationDeviceDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationDeviceDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        IReadOnlyList<MusicDeviceDto> devices = await _music.GetDevicesAsync(
            principal.BroadcasterId.ToString(),
            ct
        );
        IReadOnlyList<AutomationDeviceDto> mapped =
        [
            .. devices.Select(d => new AutomationDeviceDto(
                d.Id,
                d.Name,
                d.Type,
                d.IsActive,
                d.VolumePercent
            )),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<IReadOnlyList<AutomationPlaylistDto>>> GetPlaylistsAsync(
        AutomationPrincipal principal,
        int limit = 20,
        int offset = 0,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationPlaylistDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationPlaylistDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        IReadOnlyList<MusicPlaylistDto> playlists = await _music.GetPlaylistsAsync(
            principal.BroadcasterId.ToString(),
            offset,
            limit,
            ct
        );
        IReadOnlyList<AutomationPlaylistDto> mapped =
        [
            .. playlists.Select(p => new AutomationPlaylistDto(
                p.Id,
                p.Name,
                p.Uri,
                p.TrackCount,
                p.ImageUrl
            )),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<IReadOnlyList<AutomationObsSceneDto>>> GetObsScenesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationObsSceneDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsSceneDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<IReadOnlyList<ObsSceneDto>> scenes = await _obs.GetScenesAsync(
            principal.BroadcasterId,
            ct
        );
        if (scenes.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsSceneDto>>(
                scenes.ErrorMessage!,
                scenes.ErrorCode!
            );

        IReadOnlyList<AutomationObsSceneDto> mapped =
        [
            .. scenes.Value.Select(s => new AutomationObsSceneDto(s.Name, s.IsCurrent)),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<IReadOnlyList<AutomationObsInputDto>>> GetObsInputsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationObsInputDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsInputDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<IReadOnlyList<ObsInputDto>> inputs = await _obs.GetInputsAsync(
            principal.BroadcasterId,
            ct
        );
        if (inputs.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsInputDto>>(
                inputs.ErrorMessage!,
                inputs.ErrorCode!
            );

        IReadOnlyList<AutomationObsInputDto> mapped =
        [
            .. inputs.Value.Select(i => new AutomationObsInputDto(
                i.Name,
                i.Kind,
                i.Muted,
                i.VolumeDb
            )),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<IReadOnlyList<AutomationObsSceneItemDto>>> GetObsSceneItemsAsync(
        AutomationPrincipal principal,
        string sceneName,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationObsSceneItemDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsSceneItemDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<IReadOnlyList<ObsSceneItemDto>> items = await _obs.GetSceneItemListAsync(
            principal.BroadcasterId,
            sceneName,
            ct
        );
        if (items.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsSceneItemDto>>(
                items.ErrorMessage!,
                items.ErrorCode!
            );

        IReadOnlyList<AutomationObsSceneItemDto> mapped =
        [
            .. items.Value.Select(i => new AutomationObsSceneItemDto(
                i.SceneItemId,
                i.SourceName,
                i.Enabled
            )),
        ];
        return Result.Success(mapped);
    }

    public async Task<
        Result<IReadOnlyList<AutomationObsTransitionDto>>
    > GetObsSceneTransitionsAsync(AutomationPrincipal principal, CancellationToken ct = default)
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationObsTransitionDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsTransitionDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<IReadOnlyList<ObsTransitionDto>> transitions =
            await _obs.GetSceneTransitionListAsync(principal.BroadcasterId, ct);
        if (transitions.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsTransitionDto>>(
                transitions.ErrorMessage!,
                transitions.ErrorCode!
            );

        IReadOnlyList<AutomationObsTransitionDto> mapped =
        [
            .. transitions.Value.Select(t => new AutomationObsTransitionDto(t.Name, t.IsCurrent)),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<IReadOnlyList<AutomationObsFilterDto>>> GetObsSourceFiltersAsync(
        AutomationPrincipal principal,
        string sourceName,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<IReadOnlyList<AutomationObsFilterDto>>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsFilterDto>>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<IReadOnlyList<ObsFilterDto>> filters = await _obs.GetSourceFilterListAsync(
            principal.BroadcasterId,
            sourceName,
            ct
        );
        if (filters.IsFailure)
            return Result.Failure<IReadOnlyList<AutomationObsFilterDto>>(
                filters.ErrorMessage!,
                filters.ErrorCode!
            );

        IReadOnlyList<AutomationObsFilterDto> mapped =
        [
            .. filters.Value.Select(f => new AutomationObsFilterDto(
                f.Name,
                f.Kind,
                f.Enabled,
                f.Index
            )),
        ];
        return Result.Success(mapped);
    }

    public async Task<Result<AutomationObsStateDto>> GetObsStateAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    )
    {
        if (!principal.Scopes.Contains("read"))
            return Forbidden<AutomationObsStateDto>("read");
        Result limited = await AcquireAsync(principal, "read", ReadsPerMinute, ct);
        if (limited.IsFailure)
            return Result.Failure<AutomationObsStateDto>(
                limited.ErrorMessage!,
                limited.ErrorCode!,
                limited.ErrorDetail
            );

        Result<ObsStateDto> state = await _obs.GetStateAsync(principal.BroadcasterId, ct);
        if (state.IsFailure)
            return Result.Failure<AutomationObsStateDto>(state.ErrorMessage!, state.ErrorCode!);

        return Result.Success(
            new AutomationObsStateDto(
                state.Value.Streaming,
                state.Value.Recording,
                state.Value.RecordPaused
            )
        );
    }

    /// <summary>
    /// The basis the background run writes under. A music invoke is the token creator's own
    /// <c>music:control:write</c> action, which the gate just checked. Anything else is the channel's
    /// configuration: a pipeline or built-in command names its own basis when it runs, and an action
    /// runs because the broadcaster minted this token for it. Both name the token's creator, whose
    /// broadcast right OBS checks.
    /// </summary>
    private static OutboundSanction SanctionFor(
        BindingTarget target,
        bool needsMusicControl,
        Guid? creatorUserId
    ) =>
        needsMusicControl switch
        {
            true => OutboundSanction.UserAction(MusicControlActionKey, creatorUserId),
            false => OutboundSanction.ChannelConfiguration(
                $"automation:{target.Kind.ToString().ToLowerInvariant()}:{target.ActionType ?? target.Id}"
            ) with
            {
                ActorUserId = creatorUserId,
            },
        };

    private async Task<bool> NeedsMusicControlAsync(ResolvedTarget resolved, CancellationToken ct)
    {
        if (
            resolved.Target.Kind == BindingTargetKind.Action
            && IsMusicStep(resolved.Target.ActionType!)
        )
            return true;

        return resolved.Pipeline is { } pipeline
            && await PipelineHasStepAsync(pipeline, StreamDeckActions.MusicPrefix, ct);
    }

    /// <summary>
    /// Whether the target can start or stop the stream or a recording, as far as the invoke can tell: the
    /// caller then gets the refusal as the answer. What only shows while the run is on its way (a hotkey step
    /// inside a pipeline, a batch) is refused by the OBS transport itself.
    /// </summary>
    private async Task<bool> NeedsBroadcastAsync(
        ResolvedTarget resolved,
        AutomationInvokeRequest request,
        CancellationToken ct
    )
    {
        BindingTarget target = resolved.Target;
        if (target.Kind == BindingTargetKind.Action)
            return target.ActionType switch
            {
                "obs_hotkey" => ObsBroadcastRequests.IsBroadcastHotkey(
                    FieldValue(target, request, "hotkey_name")
                ),
                "obs_request" => ObsBroadcastRequests.NeedsRight(
                    new(FieldValue(target, request, "request_type"), null)
                ),
                { } actionType => ObsBroadcastSteps.AlwaysTypes.Contains(actionType),
                null => false,
            };

        if (resolved.Pipeline is not { } pipeline)
            return false;

        foreach (string actionType in ObsBroadcastSteps.AlwaysTypes)
            if (await PipelineHasStepAsync(pipeline, actionType, ct))
                return true;
        return false;
    }

    /// <summary>
    /// A field of an action target: the value itself, or the run variable that its <c>{field}</c>
    /// placeholder names.
    /// </summary>
    private static string FieldValue(
        BindingTarget target,
        AutomationInvokeRequest request,
        string field
    )
    {
        string value = target.Params?.GetValueOrDefault(field).ToString() ?? "";
        if (value != $"{{{field}}}")
            return value;
        return request.Variables?.TryGetValue(field, out string? given) == true ? given : "";
    }

    /// <summary>music-automation-controls.md D5 — a pipeline with a step that needs a right (any
    /// <c>music_*</c> step, a stream or recording step) needs the token's CREATOR to still hold it, checked
    /// at invoke time (not mint time) so a later demotion takes effect without having to revoke the token.</summary>
    private async Task<bool> PipelineHasStepAsync(
        PipelineEntity pipeline,
        string actionTypePrefix,
        CancellationToken ct
    )
    {
        // The pipeline is already checked. The tenant filter of a linked channel's key would hide the main
        // channel's steps, and the key would pass without the right.
        bool hasStep = await _db
            .PipelineSteps.IgnoreQueryFilters()
            .AnyAsync(
                s => s.PipelineId == pipeline.Id && s.ActionType.StartsWith(actionTypePrefix),
                ct
            );
        // DB step rows are the primary source, but no pipeline-creation path (dashboard builder or
        // automation auto-provisioning) populates them today — GraphJsonCache is the actual truth.
        // Same DB-then-JSON-fallback order PipelineEngine itself uses, so the gate never blind-spots.
        if (!hasStep && pipeline.GraphJsonCache is { Length: > 0 } graphJson)
            hasStep = graphJson.Contains($"\"{actionTypePrefix}", StringComparison.Ordinal);
        return hasStep;
    }

    private Task<bool> CreatorHoldsAsync(
        string actionKey,
        Guid? creatorUserId,
        AutomationPrincipal principal,
        CancellationToken ct
    ) => _steps.HoldsAsync(principal.BroadcasterId, creatorUserId, actionKey, ct);

    /// <summary>A request's target after the existence check; <see cref="Pipeline"/> is the pipeline it will run (for the music gate).</summary>
    private sealed record ResolvedTarget(BindingTarget Target, PipelineEntity? Pipeline);

    private async Task<Result<ResolvedTarget>> ResolveTargetAsync(
        AutomationPrincipal principal,
        AutomationInvokeRequest request,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(request.Kind))
        {
            PipelineEntity? legacy = await ResolvePipelineAsync(principal, request, ct);
            if (legacy is null && FindActionTarget(principal, request) is { } named)
                return Result.Success(new ResolvedTarget(named, null));
            if (legacy is null)
                return Errors.NotFound<ResolvedTarget>(
                    "Pipeline",
                    request.PipelineId?.ToString() ?? request.PipelineName ?? "(unspecified)"
                );

            return Result.Success(
                new ResolvedTarget(
                    new BindingTarget(BindingTargetKind.Pipeline, legacy.Id.ToString()),
                    legacy
                )
            );
        }

        Result<BindingTarget> parsed = new AutomationTargetDto(
            request.Kind,
            request.Id,
            request.ActionType,
            request.Params
        ).ToTarget();
        if (parsed.IsFailure)
            return Result.Failure<ResolvedTarget>(parsed.ErrorMessage!, parsed.ErrorCode!);

        BindingTarget target = parsed.Value;
        if (target.Kind == BindingTargetKind.Pipeline)
        {
            Guid pipelineId = Guid.Parse(target.Id!);
            PipelineEntity? pipeline = await _db.PipelinesOf(
                    await OwnerChannelsAsync(principal, ct)
                )
                .FirstOrDefaultAsync(p => p.Id == pipelineId && p.IsEnabled, ct);

            return (pipeline is null) switch
            {
                true => Errors.NotFound<ResolvedTarget>("Pipeline", target.Id!),
                false => Result.Success(new ResolvedTarget(target, pipeline)),
            };
        }

        // A command id that is not a guid is a built-in key: it has no row to look up here.
        if (
            target.Kind == BindingTargetKind.Command
            && Guid.TryParse(target.Id, out Guid commandId)
        )
        {
            List<Guid> ownerChannels = await OwnerChannelsAsync(principal, ct);
            Command? command = await _db.CommandsOf(ownerChannels)
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == commandId && c.IsEnabled, ct);
            if (command is null)
                return Errors.NotFound<ResolvedTarget>("Command", target.Id!);

            PipelineEntity? bound = command.PipelineId switch
            {
                null => null,
                Guid boundPipelineId => await _db.PipelinesOf(ownerChannels)
                    .FirstOrDefaultAsync(p => p.Id == boundPipelineId, ct),
            };

            return Result.Success(new ResolvedTarget(target, bound));
        }

        return Result.Success(new ResolvedTarget(target, null));
    }

    private async Task<PipelineEntity?> ResolvePipelineAsync(
        AutomationPrincipal principal,
        AutomationInvokeRequest request,
        CancellationToken ct
    )
    {
        IQueryable<PipelineEntity> pipelines = _db.PipelinesOf(
                await OwnerChannelsAsync(principal, ct)
            )
            .Where(p => p.IsEnabled);
        if (request.PipelineId is { } id)
            return await pipelines.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (string.IsNullOrWhiteSpace(request.PipelineName))
            return null;

        // Both channels may hold the name: the main channel's pipeline goes first.
        return await pipelines
            .Where(p => p.Name == request.PipelineName)
            .OrderBy(p => p.BroadcasterId == principal.BroadcasterId)
            .FirstOrDefaultAsync(ct);
    }

    // The channels whose pipelines and commands a key may use: its own channel and the main channel.
    private Task<List<Guid>> OwnerChannelsAsync(
        AutomationPrincipal principal,
        CancellationToken ct
    ) => ConfigOwner.OwnAndConfigAsync(_db, principal.BroadcasterId, ct);

    /// <summary>Per-token per-operation window bucket; the denial carries the Retry-After seconds in the detail.</summary>
    private async Task<Result> AcquireAsync(
        AutomationPrincipal principal,
        string operation,
        int permitLimit,
        CancellationToken ct
    )
    {
        RateLimitLease lease = await _rateLimiter.AcquireAsync(
            $"automation:{principal.TokenId}:{operation}",
            permitLimit,
            Window,
            ct
        );
        if (lease.IsAcquired)
            return Result.Success();
        int retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(lease.RetryAfter.TotalSeconds));
        return Result.Failure(
            $"Rate limit exceeded for '{operation}' — retry in {retryAfterSeconds}s.",
            "RATE_LIMITED",
            retryAfterSeconds.ToString()
        );
    }

    private static Result<T> Forbidden<T>(string scope) =>
        Result.Failure<T>($"This token lacks the '{scope}' scope.", "FORBIDDEN");
}
