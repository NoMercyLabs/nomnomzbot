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
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using Timer = NomNomzBot.Domain.Commands.Entities.Timer;

namespace NomNomzBot.Infrastructure.Tests.Obs;

internal delegate Task<Result> SaveWithTarget(IServiceProvider services, BindingTarget target);

internal delegate Task<Result> SaveById(IServiceProvider services, string id);

internal delegate Task<Result> SaveByIdWithTarget(
    IServiceProvider services,
    string id,
    BindingTarget target
);

/// <summary>
/// One place that holds a pipeline and later runs it. <see cref="Loosen"/> changes who can use it or how;
/// a request that this place does not have is null.
/// </summary>
internal sealed record WayIn(Type Row, SaveWithTarget Create)
{
    public string IdColumn { get; init; } = "Id";
    public SaveByIdWithTarget? Loosen { get; init; }
    public SaveByIdWithTarget? Repoint { get; init; }
    public SaveById? Disable { get; init; }
    public SaveById? Enable { get; init; }
    public SaveById? Delete { get; init; }
}

/// <summary>Every service that saves a pipeline binding, with the requests its controller sends.</summary>
internal static class BroadcastWaysIn
{
    private static readonly Guid Channel = BroadcastGuardRig.Channel;
    private static readonly Guid Helper = BroadcastGuardRig.Helper;
    private static readonly string ChannelText = Channel.ToString();

    public static readonly IReadOnlyDictionary<string, WayIn> All = new Dictionary<string, WayIn>
    {
        ["command"] = Command(),
        ["chat trigger"] = ChatTrigger(),
        ["timer"] = Timer(),
        ["event response"] = EventResponse(),
        ["scheduled task"] = ScheduledTask(),
        ["reward"] = Reward(),
        ["store item"] = StoreItem(),
        ["giveaway"] = Giveaway(),
        ["chat filter"] = ChatFilter(),
        ["inbound webhook"] = InboundWebhook(),
        ["automation token"] = AutomationToken(),
    };

    private static TService Of<TService>(IServiceProvider services)
        where TService : notnull => services.GetRequiredService<TService>();

    private static WayIn Command() =>
        new(
            typeof(Command),
            async (services, target) =>
                await Of<ICommandService>(services)
                    .CreateAsync(
                        ChannelText,
                        new()
                        {
                            Name = "end",
                            Tier = "pipeline",
                            MinPermissionLevel = "Moderator",
                            Target = target,
                        }
                    )
        )
        {
            IdColumn = "Name",
            Loosen = async (services, name, _) =>
                await Of<ICommandService>(services)
                    .UpdateAsync(ChannelText, name, new() { MinPermissionLevel = "Everyone" }),
            Repoint = async (services, name, target) =>
                await Of<ICommandService>(services)
                    .UpdateAsync(ChannelText, name, new() { Target = target }),
            Disable = async (services, name) =>
                await Of<ICommandService>(services)
                    .UpdateAsync(ChannelText, name, new() { IsEnabled = false }),
            Enable = async (services, name) =>
                await Of<ICommandService>(services)
                    .UpdateAsync(ChannelText, name, new() { IsEnabled = true }),
            Delete = async (services, name) =>
                await Of<ICommandService>(services).DeleteAsync(ChannelText, name),
        };

    private static WayIn ChatTrigger() =>
        new(
            typeof(ChatTrigger),
            async (services, target) =>
                await Of<IChatTriggerService>(services)
                    .CreateAsync(
                        ChannelText,
                        new()
                        {
                            Pattern = "good night",
                            MinPermissionLevel = "Moderator",
                            Target = target,
                        }
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<IChatTriggerService>(services)
                    .UpdateAsync(
                        ChannelText,
                        Guid.Parse(id),
                        new() { MinPermissionLevel = "Everyone" }
                    ),
            Repoint = async (services, id, target) =>
                await Of<IChatTriggerService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { Target = target }),
            Disable = async (services, id) =>
                await Of<IChatTriggerService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { IsEnabled = false }),
            Enable = async (services, id) =>
                await Of<IChatTriggerService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { IsEnabled = true }),
            Delete = async (services, id) =>
                await Of<IChatTriggerService>(services).DeleteAsync(ChannelText, Guid.Parse(id)),
        };

    private static WayIn Timer() =>
        new(
            typeof(Timer),
            async (services, target) =>
                await Of<ITimerManagementService>(services)
                    .CreateAsync(
                        ChannelText,
                        new()
                        {
                            Name = "end",
                            Messages = [],
                            Target = target,
                        }
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<ITimerManagementService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { IntervalMinutes = 5 }),
            Repoint = async (services, id, target) =>
                await Of<ITimerManagementService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { Target = target }),
            Disable = async (services, id) =>
                await Of<ITimerManagementService>(services)
                    .UpdateAsync(ChannelText, Guid.Parse(id), new() { IsEnabled = false }),
            Enable = async (services, id) =>
                await Of<ITimerManagementService>(services)
                    .ToggleAsync(ChannelText, Guid.Parse(id)),
            Delete = async (services, id) =>
                await Of<ITimerManagementService>(services)
                    .DeleteAsync(ChannelText, Guid.Parse(id)),
        };

    private static WayIn EventResponse() =>
        new(
            typeof(EventResponse),
            async (services, target) =>
                await Of<IEventResponseService>(services)
                    .UpsertAsync(ChannelText, "channel.raid", new() { Target = target })
        )
        {
            IdColumn = "EventType",
            Loosen = async (services, type, _) =>
                await Of<IEventResponseService>(services)
                    .UpsertAsync(
                        ChannelText,
                        type,
                        new() { Metadata = new() { ["minViewers"] = "1" } }
                    ),
            Repoint = async (services, type, target) =>
                await Of<IEventResponseService>(services)
                    .UpsertAsync(ChannelText, type, new() { Target = target }),
            Disable = async (services, type) =>
                await Of<IEventResponseService>(services)
                    .UpsertAsync(ChannelText, type, new() { IsEnabled = false }),
            Enable = async (services, type) =>
                await Of<IEventResponseService>(services)
                    .UpsertAsync(ChannelText, type, new() { IsEnabled = true }),
            Delete = async (services, type) =>
                await Of<IEventResponseService>(services)
                    .ResetToDefaultAsync(ChannelText, type, confirmed: true),
        };

    private static WayIn ScheduledTask() =>
        new(
            typeof(ScheduledPipelineTask),
            async (services, target) =>
                await Of<IScheduledPipelineService>(services)
                    .ScheduleTargetAsync(
                        Channel,
                        target,
                        60,
                        new Dictionary<string, string>(),
                        Helper.ToString(),
                        "helper"
                    )
        );

    private static WayIn Reward() =>
        new(
            typeof(Reward),
            async (services, target) =>
                await Of<IRewardService>(services)
                    .CreateAsync(
                        ChannelText,
                        new()
                        {
                            Title = "End it",
                            Cost = 50_000,
                            Target = target,
                        },
                        pushToTwitch: false
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<IRewardService>(services).UpdateAsync(ChannelText, id, new() { Cost = 1 }),
            Repoint = async (services, id, target) =>
                await Of<IRewardService>(services)
                    .UpdateAsync(ChannelText, id, new() { Target = target }),
            Disable = async (services, id) =>
                await Of<IRewardService>(services)
                    .UpdateAsync(ChannelText, id, new() { IsEnabled = false }),
            Enable = async (services, id) =>
                await Of<IRewardService>(services)
                    .UpdateAsync(ChannelText, id, new() { IsEnabled = true }),
            Delete = async (services, id) =>
                await Of<IRewardService>(services).DeleteAsync(ChannelText, id),
        };

    private static WayIn StoreItem() =>
        new(
            typeof(CatalogItem),
            async (services, target) =>
                await Of<ICatalogService>(services)
                    .CreateItemAsync(
                        Channel,
                        new(
                            "End it",
                            Description: null,
                            "pipeline",
                            Cost: 50_000,
                            IconUrl: null,
                            IsEnabled: true,
                            "Everyone",
                            PipelineId: null,
                            CooldownSeconds: 0,
                            CooldownPerUser: false,
                            StockLimit: null,
                            MaxPerViewerPerStream: null,
                            SortOrder: 0,
                            Target: target
                        )
                    )
        )
        {
            Loosen = async (services, id, _) => await UpdateItemAsync(services, id, cost: 1),
            Repoint = async (services, id, target) =>
                await UpdateItemAsync(services, id, target: target),
            Disable = async (services, id) => await UpdateItemAsync(services, id, enabled: false),
            Enable = async (services, id) => await UpdateItemAsync(services, id, enabled: true),
            Delete = async (services, id) =>
                await Of<ICatalogService>(services).DeleteItemAsync(Channel, Guid.Parse(id)),
        };

    private static async Task<Result> UpdateItemAsync(
        IServiceProvider services,
        string id,
        long? cost = null,
        bool? enabled = null,
        BindingTarget? target = null
    ) =>
        await Of<ICatalogService>(services)
            .UpdateItemAsync(
                Channel,
                Guid.Parse(id),
                new(
                    Name: null,
                    Description: null,
                    Cost: cost,
                    IconUrl: null,
                    IsEnabled: enabled,
                    Permission: null,
                    PipelineId: null,
                    CooldownSeconds: null,
                    CooldownPerUser: null,
                    StockLimit: null,
                    MaxPerViewerPerStream: null,
                    SortOrder: null,
                    Target: target
                )
            );

    // A giveaway is saved whole, so every request carries its prize.
    private static WayIn Giveaway() =>
        new(
            typeof(Giveaway),
            async (services, target) =>
                await Of<IGiveawayService>(services).CreateAsync(Channel, GiveawayWith(target))
        )
        {
            Loosen = async (services, id, target) =>
                await Of<IGiveawayService>(services)
                    .UpdateAsync(
                        Channel,
                        Guid.Parse(id),
                        GiveawayWith(target) with
                        {
                            WinnerCount = 3,
                        }
                    ),
            Repoint = async (services, id, target) =>
                await Of<IGiveawayService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), GiveawayWith(target)),
            Delete = async (services, id) =>
                await Of<IGiveawayService>(services).DeleteAsync(Channel, Guid.Parse(id)),
        };

    private static UpsertGiveawayRequest GiveawayWith(BindingTarget target) =>
        new(
            "End it",
            GiveawayEntryMode.Keyword,
            Keyword: "!join",
            PrizeMode: GiveawayPrizeMode.Pipeline,
            PrizePipelineId: Guid.Parse(target.Id!),
            Target: target
        );

    private static WayIn ChatFilter() =>
        new(
            typeof(ChatFilter),
            async (services, target) =>
                await Of<IChatFilterService>(services)
                    .CreateAsync(
                        Channel,
                        new()
                        {
                            FilterType = ChatFilterType.Regex,
                            Name = "end",
                            Action = ChatFilterAction.Delete,
                            Pattern = "goodnight",
                            Target = target,
                        }
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<IChatFilterService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { Pattern = "hello" }),
            Repoint = async (services, id, target) =>
                await Of<IChatFilterService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { Target = target }),
            Disable = async (services, id) =>
                await Of<IChatFilterService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { IsEnabled = false }),
            Enable = async (services, id) =>
                await Of<IChatFilterService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { IsEnabled = true }),
            Delete = async (services, id) =>
                await Of<IChatFilterService>(services).DeleteAsync(Channel, Guid.Parse(id)),
        };

    // A new address is a new way to start the pipeline.
    private static WayIn InboundWebhook() =>
        new(
            typeof(InboundWebhookEndpoint),
            async (services, target) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .CreateAsync(
                        Channel,
                        Helper,
                        new()
                        {
                            Name = "end",
                            Adapter = WebhookAdapterKind.Kofi,
                            VerificationSecret = "kofi-check",
                            Target = target,
                        }
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .RotateTokenAsync(Channel, Guid.Parse(id)),
            Repoint = async (services, id, target) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { Target = target }),
            Disable = async (services, id) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { IsEnabled = false }),
            Enable = async (services, id) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .UpdateAsync(Channel, Guid.Parse(id), new() { IsEnabled = true }),
            Delete = async (services, id) =>
                await Of<IInboundWebhookEndpointService>(services)
                    .DeleteAsync(Channel, Guid.Parse(id)),
        };

    private static WayIn AutomationToken() =>
        new(
            typeof(AutomationApiToken),
            async (services, target) =>
                await Of<IAutomationApiTokenService>(services)
                    .CreateAsync(
                        Channel,
                        Helper,
                        new()
                        {
                            Name = "deck",
                            Scopes = ["invoke"],
                            AllowedTargets = [AutomationTargetDto.From(target)],
                        }
                    )
        )
        {
            Loosen = async (services, id, _) =>
                await Of<IAutomationApiTokenService>(services)
                    .RotateAsync(Channel, Guid.Parse(id), Helper),
            Delete = async (services, id) =>
                await Of<IAutomationApiTokenService>(services)
                    .RevokeAsync(Channel, Guid.Parse(id), Helper),
        };
}
