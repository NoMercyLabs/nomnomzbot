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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Discord;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Discord.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// Notification rules (discord.md §3.2). Validates the (connection, trigger) uniqueness, the ping-role
/// ownership, the milestone fields, and the message/embed templates against the S042 helper registry
/// (<see cref="TemplateHelperContext.Discord"/>); renders previews through <see cref="ITemplateResolver"/> —
/// the SAME engine <see cref="DiscordNotificationDispatcher"/> posts with (S-TWO-TEMPLATE-ENGINES).
/// <see cref="CurrentEmbedConfigVersion"/> is the single source of truth for the <c>EmbedConfig</c> shape; on
/// read a stale row is upcast in memory (additive Newtonsoft changes need no version bump, so v1 is current).
/// </summary>
public sealed class DiscordNotificationConfigService : IDiscordNotificationConfigService
{
    /// <summary>The current EmbedConfig shape version. Only a breaking reshape raises it + adds an upcast step.</summary>
    private const int CurrentEmbedConfigVersion = DiscordConfigDefaults.EmbedConfigVersion;

    // A rule saved before a trigger lost its offer must keep saving, so the unfired names stay accepted.
    private static readonly IReadOnlyList<string> AllowedTriggers =
    [
        .. DiscordConfigDefaults.NotificationTriggers,
        .. DiscordConfigDefaults.UnfiredTriggers,
    ];

    private readonly IApplicationDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITemplateResolver _templateResolver;
    private readonly ITemplateHelperValidator _templateHelperValidator;
    private readonly IEventBus _eventBus;
    private readonly IDiscordBotGateway _gateway;

    public DiscordNotificationConfigService(
        IApplicationDbContext db,
        IUnitOfWork unitOfWork,
        ITemplateResolver templateResolver,
        ITemplateHelperValidator templateHelperValidator,
        IEventBus eventBus,
        IDiscordBotGateway gateway
    )
    {
        _gateway = gateway;
        _eventBus = eventBus;
        _db = db;
        _unitOfWork = unitOfWork;
        _templateResolver = templateResolver;
        _templateHelperValidator = templateHelperValidator;
    }

    public Result<IReadOnlyList<DiscordNotificationTriggerDto>> GetTriggers()
    {
        IReadOnlyList<DiscordNotificationTriggerDto> triggers =
        [
            .. DiscordConfigDefaults.NotificationTriggerCatalog.Select(
                trigger => new DiscordNotificationTriggerDto(
                    trigger.Name,
                    trigger.LabelKey,
                    trigger.Placeholders
                )
            ),
        ];
        return Result.Success(triggers);
    }

    public async Task<Result<IReadOnlyList<DiscordNotificationConfigDto>>> GetConfigsAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        List<DiscordNotificationConfig> configs = await _db
            .DiscordNotificationConfigs.Where(c =>
                c.BroadcasterId == broadcasterId && c.GuildConnectionId == connectionId
            )
            .OrderBy(c => c.TriggerType)
            .ToListAsync(ct);

        IReadOnlyList<DiscordNotificationConfigDto> dtos = [.. configs.Select(ToDto)];
        return Result.Success(dtos);
    }

    public async Task<Result<DiscordNotificationConfigDto>> CreateConfigAsync(
        Guid broadcasterId,
        Guid connectionId,
        CreateDiscordNotificationConfigRequest request,
        CancellationToken ct = default
    )
    {
        Result validation = await ValidateAsync(
            broadcasterId,
            connectionId,
            request.TriggerType,
            request.TargetChannelId,
            request.PingRoleId,
            request.MilestoneType,
            request.MilestoneThreshold,
            request.MessageTemplate,
            request.EmbedConfig,
            ct
        );
        if (validation.IsFailure)
            return Result.Failure<DiscordNotificationConfigDto>(
                validation.ErrorMessage,
                validation.ErrorCode
            );

        bool connectionExists = await _db.DiscordGuildConnections.AnyAsync(
            c => c.Id == connectionId && c.BroadcasterId == broadcasterId,
            ct
        );
        if (!connectionExists)
            return Errors.NotFound<DiscordNotificationConfigDto>(
                "Discord connection",
                connectionId.ToString()
            );

        // Removed rules included: the unique index still counts them, so adding one again revives its row.
        DiscordNotificationConfig? row = await _db
            .DiscordNotificationConfigs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && c.GuildConnectionId == connectionId
                    && c.TriggerType == request.TriggerType,
                ct
            );
        if (row is { DeletedAt: null })
            return Result.Failure<DiscordNotificationConfigDto>(
                $"A '{request.TriggerType}' rule already exists for this connection.",
                "ALREADY_EXISTS"
            );

        Result onOwnServer = await DiscordServerMembership.RequireChannelAsync(
            _db,
            _gateway,
            broadcasterId,
            connectionId,
            request.TargetChannelId,
            ct
        );
        if (onOwnServer.IsFailure)
            return Result.Failure<DiscordNotificationConfigDto>(
                onOwnServer.ErrorMessage,
                onOwnServer.ErrorCode
            );

        // A go-live rule made with no message starts with the ready go-live message, and the ready embed
        // when it brings none. A rule that brings its own message is stored as sent.
        bool readyGoLive =
            request.TriggerType == "go_live" && string.IsNullOrWhiteSpace(request.MessageTemplate);
        DiscordEmbedConfig? embed = DiscordEmbedMapper.ToDomain(request.EmbedConfig);

        DiscordNotificationConfig config =
            row
            ?? new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = broadcasterId,
                GuildConnectionId = connectionId,
                TriggerType = request.TriggerType,
            };
        config.DeletedAt = null;
        config.DeletedBy = null;
        config.Enabled = request.Enabled;
        config.TargetChannelId = request.TargetChannelId.Trim();
        config.PingRoleId = request.PingRoleId;
        config.MessageTemplate = readyGoLive switch
        {
            true => DiscordConfigDefaults.GoLiveMessage,
            false => request.MessageTemplate,
        };
        config.EmbedConfig = readyGoLive ? embed ?? DiscordConfigDefaults.GoLiveEmbed : embed;
        config.MilestoneType = request.MilestoneType;
        config.MilestoneThreshold = request.MilestoneThreshold;
        config.ConfigSchemaVersion = CurrentEmbedConfigVersion;

        if (row is null)
            _db.DiscordNotificationConfigs.Add(config);
        await _unitOfWork.SaveChangesAsync(ct);
        await DiscordConfigChangePublisher.PublishAsync(
            _eventBus,
            broadcasterId,
            config.Id,
            "created",
            ct
        );

        return Result.Success(ToDto(config));
    }

    public async Task<Result<DiscordNotificationConfigDto>> UpdateConfigAsync(
        Guid broadcasterId,
        Guid configId,
        UpdateDiscordNotificationConfigRequest request,
        CancellationToken ct = default
    )
    {
        DiscordNotificationConfig? config =
            await _db.DiscordNotificationConfigs.FirstOrDefaultAsync(
                c => c.Id == configId && c.BroadcasterId == broadcasterId,
                ct
            );
        if (config is null)
            return Errors.NotFound<DiscordNotificationConfigDto>(
                "Discord config",
                configId.ToString()
            );

        Result validation = await ValidateAsync(
            broadcasterId,
            config.GuildConnectionId,
            config.TriggerType,
            request.TargetChannelId,
            request.PingRoleId,
            request.MilestoneType,
            request.MilestoneThreshold,
            request.MessageTemplate,
            request.EmbedConfig,
            ct
        );
        if (validation.IsFailure)
            return Result.Failure<DiscordNotificationConfigDto>(
                validation.ErrorMessage,
                validation.ErrorCode
            );

        // An unchanged channel is not asked again, so a rule can be switched off while Discord is down. The
        // dispatcher checks the channel at every post, so an old rule cannot slip through here.
        string targetChannelId = request.TargetChannelId.Trim();
        if (targetChannelId != config.TargetChannelId)
        {
            Result onOwnServer = await DiscordServerMembership.RequireChannelAsync(
                _db,
                _gateway,
                broadcasterId,
                config.GuildConnectionId,
                targetChannelId,
                ct
            );
            if (onOwnServer.IsFailure)
                return Result.Failure<DiscordNotificationConfigDto>(
                    onOwnServer.ErrorMessage,
                    onOwnServer.ErrorCode
                );
        }

        config.Enabled = request.Enabled;
        config.TargetChannelId = targetChannelId;
        config.PingRoleId = request.PingRoleId;
        config.MessageTemplate = request.MessageTemplate;
        config.EmbedConfig = DiscordEmbedMapper.ToDomain(request.EmbedConfig);
        config.MilestoneType = request.MilestoneType;
        config.MilestoneThreshold = request.MilestoneThreshold;
        // Writing persists the upcast: the row now holds the current EmbedConfig shape + version.
        config.ConfigSchemaVersion = CurrentEmbedConfigVersion;

        await _unitOfWork.SaveChangesAsync(ct);
        await DiscordConfigChangePublisher.PublishAsync(
            _eventBus,
            broadcasterId,
            config.Id,
            "updated",
            ct
        );
        return Result.Success(ToDto(config));
    }

    public async Task<Result> DeleteConfigAsync(
        Guid broadcasterId,
        Guid configId,
        CancellationToken ct = default
    )
    {
        DiscordNotificationConfig? config =
            await _db.DiscordNotificationConfigs.FirstOrDefaultAsync(
                c => c.Id == configId && c.BroadcasterId == broadcasterId,
                ct
            );
        if (config is null)
            return Errors.NotFound<object>("Discord config", configId.ToString());

        _db.DiscordNotificationConfigs.Remove(config); // soft-delete via interceptor
        await _db.SaveChangesAsync(ct);
        await DiscordConfigChangePublisher.PublishAsync(
            _eventBus,
            broadcasterId,
            config.Id,
            "deleted",
            ct
        );
        return Result.Success();
    }

    public async Task<Result<DiscordNotificationPreviewDto>> PreviewAsync(
        Guid broadcasterId,
        Guid configId,
        CancellationToken ct = default
    )
    {
        DiscordNotificationConfig? config =
            await _db.DiscordNotificationConfigs.FirstOrDefaultAsync(
                c => c.Id == configId && c.BroadcasterId == broadcasterId,
                ct
            );
        if (config is null)
            return Errors.NotFound<DiscordNotificationPreviewDto>(
                "Discord config",
                configId.ToString()
            );

        // Sample variables so the streamer sees a realistic preview without a live stream — rendered
        // through the SAME ITemplateResolver DiscordNotificationDispatcher posts with, so preview never
        // diverges from what actually gets sent (S-TWO-TEMPLATE-ENGINES).
        Dictionary<string, string> sample = SampleVariables(config.TriggerType);

        string content = await _templateResolver.ResolveAsync(
            config.MessageTemplate ?? string.Empty,
            sample,
            broadcasterId,
            ct
        );

        DiscordEmbedDto? embed = DiscordEmbedMapper.ToDto(config.EmbedConfig);
        DiscordEmbedDto? renderedEmbed = (embed is null) switch
        {
            true => null,
            false => await DiscordEmbedMapper.RenderTemplatesAsync(
                embed,
                t => _templateResolver.ResolveAsync(t, sample, broadcasterId, ct)
            ),
        };

        string? pingMention = (config.PingRoleId is null) switch
        {
            true => null,
            false => await ResolvePingMentionAsync(config.PingRoleId.Value, ct),
        };

        return Result.Success(
            new DiscordNotificationPreviewDto(content, renderedEmbed, pingMention)
        );
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private async Task<Result> ValidateAsync(
        Guid broadcasterId,
        Guid connectionId,
        string triggerType,
        string targetChannelId,
        Guid? pingRoleId,
        string? milestoneType,
        int? milestoneThreshold,
        string? messageTemplate,
        DiscordEmbedDto? embed,
        CancellationToken ct
    )
    {
        if (!AllowedTriggers.Contains(triggerType))
            return Errors.ValidationFailed($"Unknown trigger type '{triggerType}'.");

        if (string.IsNullOrWhiteSpace(targetChannelId))
            return Errors.ValidationFailed("A target Discord channel is required.");

        bool isMilestone = triggerType == "milestone";
        bool hasMilestoneFields = milestoneType is not null && milestoneThreshold is not null;
        if (isMilestone != hasMilestoneFields)
            return Errors.ValidationFailed(
                "Milestone type and threshold are required for (and only for) the milestone trigger."
            );

        Result templateValidation = ValidateTemplates(messageTemplate, embed);
        if (templateValidation.IsFailure)
            return templateValidation;

        if (pingRoleId is { } roleId)
        {
            bool roleBelongs = await _db.DiscordNotificationRoles.AnyAsync(
                r =>
                    r.Id == roleId
                    && r.BroadcasterId == broadcasterId
                    && r.GuildConnectionId == connectionId,
                ct
            );
            if (!roleBelongs)
                return Errors.ValidationFailed("The ping role does not belong to this connection.");
        }

        return Result.Success();
    }

    /// <summary>S042 save-time guard for Discord (S-TWO-TEMPLATE-ENGINES): rejects an unknown/misspelled
    /// helper key by name in the message template or any templated embed field, the same way command,
    /// event-response, timer and pipeline templates are already guarded.</summary>
    private Result ValidateTemplates(string? messageTemplate, DiscordEmbedDto? embed)
    {
        Result messageValidation = _templateHelperValidator.Validate(
            messageTemplate,
            TemplateHelperContext.Discord
        );
        if (messageValidation.IsFailure)
            return messageValidation;

        if (embed is null)
            return Result.Success();

        foreach (string? field in EmbedTemplateFields(embed))
        {
            Result fieldValidation = _templateHelperValidator.Validate(
                field,
                TemplateHelperContext.Discord
            );
            if (fieldValidation.IsFailure)
                return fieldValidation;
        }

        return Result.Success();
    }

    private static IEnumerable<string?> EmbedTemplateFields(DiscordEmbedDto embed)
    {
        yield return embed.Title;
        yield return embed.Description;
        yield return embed.FooterText;
        yield return embed.ThumbnailUrl;
        yield return embed.ImageUrl;
        yield return embed.TitleUrl;
        yield return embed.AuthorName;
        yield return embed.AuthorIconUrl;
        yield return embed.AuthorUrl;
        yield return embed.FooterIconUrl;
        yield return embed.ButtonLabel;
        yield return embed.ButtonUrl;
        if (embed.Fields is null)
            yield break;
        foreach (DiscordEmbedFieldDto field in embed.Fields)
        {
            yield return field.Name;
            yield return field.Value;
        }
    }

    private async Task<string?> ResolvePingMentionAsync(Guid pingRoleId, CancellationToken ct)
    {
        string? discordRoleId = await _db
            .DiscordNotificationRoles.Where(r => r.Id == pingRoleId)
            .Select(r => r.DiscordRoleId)
            .FirstOrDefaultAsync(ct);
        return discordRoleId is null ? null : $"<@&{discordRoleId}>";
    }

    private static Dictionary<string, string> SampleVariables(string triggerType) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["broadcaster"] = "SampleStreamer",
            ["channel.name"] = "SampleStreamer",
            ["channel.title"] = "Sample stream title",
            ["channel.game"] = "Just Chatting",
            ["title"] = "Sample stream title",
            ["game"] = "Just Chatting",
            ["channel.platform"] = "Twitch",
            ["channel.url"] = "https://www.twitch.tv/SampleStreamer",
            ["stream.url"] = "https://www.twitch.tv/SampleStreamer",
            ["channel.login"] = "samplestreamer",
            ["channel.avatar"] =
                "https://static-cdn.jtvnw.net/jtv_user_pictures/samplestreamer.png",
            ["stream.thumbnail"] =
                "https://static-cdn.jtvnw.net/previews-ttv/live_user_samplestreamer-1280x720.jpg",
            ["trigger.type"] = triggerType,
            ["channel.display"] = "SampleStreamer",
            ["user"] = "SampleViewer",
            ["tier"] = "Tier 1",
            ["count"] = "5",
            ["bits"] = "100",
            ["amount"] = "100 bits",
            ["message"] = "Love the stream!",
            ["viewers"] = "42",
            ["duration"] = "2h 15m",
            ["months"] = "6",
            ["streak"] = "3",
            ["poll.title"] = "Which game next?",
            ["poll.winner"] = "Puzzle game",
            ["poll.winner.votes"] = "24",
            ["poll.results"] = "Puzzle game: 24 | Racing game: 12",
            ["prediction.title"] = "Will we win this one?",
            ["prediction.winner"] = "Yes",
            ["prediction.winner.points"] = "12000",
            ["prediction.winner.users"] = "8",
        };

    private static DiscordNotificationConfigDto ToDto(DiscordNotificationConfig c) =>
        new(
            c.Id,
            c.GuildConnectionId,
            c.TriggerType,
            c.Enabled,
            c.TargetChannelId,
            c.PingRoleId,
            c.MessageTemplate,
            DiscordEmbedMapper.ToDto(UpcastEmbed(c)),
            c.MilestoneType,
            c.MilestoneThreshold,
            c.CreatedAt,
            c.UpdatedAt
        );

    /// <summary>
    /// Forward-migrates a stale <c>EmbedConfig</c> to the current shape on read (discord.md §3.2). With
    /// <see cref="CurrentEmbedConfigVersion"/> = 1 and Newtonsoft tolerating additive changes, no upcast step
    /// is needed yet; the chain is the anchor for the first breaking reshape.
    /// </summary>
    private static DiscordEmbedConfig? UpcastEmbed(DiscordNotificationConfig c)
    {
        // No breaking version exists yet (v1 is current). When one lands, chain per-version upcast steps here
        // from c.ConfigSchemaVersion up to CurrentEmbedConfigVersion before returning.
        return c.EmbedConfig;
    }
}
