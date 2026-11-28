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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.AutomationApi.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Rewards;
using NomNomzBot.Infrastructure.Tests.Billing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Webhooks;
using NSubstitute;
using Timer = NomNomzBot.Domain.Commands.Entities.Timer;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// One request surface that stores a binding, reduced to what the permission tests need. <c>legacy</c> is the
/// old pipeline-id field; a surface without one ignores it.
/// </summary>
internal sealed record BindingSurface(
    Func<BindingTarget?, Guid?, Task<Result>> Create,
    Func<BindingTarget?, Guid?, Task<Result>> Update,
    Func<Guid, Task> SeedBoundRow,
    Func<Task<List<string?>>> StoredBindings
);

internal static class BindingPermissionSurfaces
{
    public static readonly Guid Channel = Guid.Parse("0192b000-0000-7000-8000-0000000000c1");
    private static readonly Guid RowId = Guid.Parse("0192b000-0000-7000-8000-0000000000c2");
    private static readonly string Chan = Channel.ToString();

    public static BindingSurface For(
        string name,
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    ) =>
        name switch
        {
            "command" => ForCommand(db, guard, user),
            "timer" => ForTimer(db, guard, user),
            "event-response" => ForEventResponse(db, guard, user),
            "reward" => ForReward(db, guard, user),
            "chat-trigger" => ForChatTrigger(db, guard, user),
            "chat-filter" => ForChatFilter(db, guard, user),
            "catalog" => ForCatalog(db, guard, user),
            "webhook" => ForWebhook(db, guard, user),
            "giveaway" => ForGiveaway(db, guard, user),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };

    public static AutomationApiTokenService Tokens(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    ) =>
        new(
            db,
            new RecordingEventBus(),
            TimeProvider.System,
            new AutomationEventRegistry([new SupporterReceivedEventDescriptor()]),
            new BindingAccess(guard, user)
        );

    private static async Task<Result> Plain<T>(Task<Result<T>> call)
    {
        Result<T> result = await call;
        return result.IsSuccess
            ? Result.Success()
            : Result.Failure(result.ErrorMessage!, result.ErrorCode);
    }

    private static Func<Task<List<string?>>> Bindings<T>(IQueryable<T> rows)
        where T : class, IBindingTargetHolder =>
        async () =>
            [.. (await rows.AsNoTracking().ToListAsync()).Select(r => r.GetBindingTarget()?.Id)];

    private static Func<Guid, Task> Seed<T>(AuthDbContext db, Func<Guid, T> row)
        where T : class =>
        async pipelineId =>
        {
            db.Add(row(pipelineId));
            await db.SaveChangesAsync();
        };

    private static BindingSurface ForCommand(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([]),
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Chan,
                        new()
                        {
                            Name = "bound",
                            Tier = "pipeline",
                            Target = target,
                            PipelineId = legacy,
                        }
                    )
                ),
            (target, legacy) =>
                Plain(
                    sut.UpdateAsync(Chan, "bound", new() { Target = target, PipelineId = legacy })
                ),
            Seed(
                db,
                id => new Command
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Name = "bound",
                    NameNormalized = "bound",
                    Tier = "pipeline",
                    PipelineId = id,
                }
            ),
            Bindings(db.Commands)
        );
    }

    private static BindingSurface ForTimer(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        TimerManagementService sut = new(
            db,
            new RecordingEventBus(),
            TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Chan,
                        new()
                        {
                            Name = "bound",
                            Messages = [],
                            Target = target,
                            PipelineId = legacy,
                        }
                    )
                ),
            (target, legacy) =>
                Plain(sut.UpdateAsync(Chan, RowId, new() { Target = target, PipelineId = legacy })),
            Seed(
                db,
                id => new Timer
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Name = "bound",
                    Messages = [],
                    PipelineId = id,
                }
            ),
            Bindings(db.Timers)
        );
    }

    private static BindingSurface ForEventResponse(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        EventResponseService sut = new(
            db,
            new RecordingEventBus(),
            new TemplateHelperValidator(),
            new BindingAccess(guard, user)
        );
        Task<Result> Upsert(BindingTarget? target, Guid? legacy) =>
            Plain(
                sut.UpsertAsync(
                    Chan,
                    "channel.raid",
                    new() { Target = target, PipelineId = legacy }
                )
            );
        return new(
            Upsert,
            Upsert,
            Seed(
                db,
                id => new EventResponse
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    EventType = "channel.raid",
                    ResponseType = "pipeline",
                    FollowsPlatformDefault = false,
                    PipelineId = id,
                }
            ),
            Bindings(db.EventResponses)
        );
    }

    private static BindingSurface ForReward(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = RowId,
                TwitchChannelId = "tw-binding",
                Name = "binding",
                NameNormalized = "binding",
            }
        );
        db.SaveChanges();
        ITwitchChannelPointsApi points = Substitute.For<ITwitchChannelPointsApi>();
        points
            .GetCustomRewardsAsync(
                Arg.Any<Guid>(),
                onlyManageableRewards: Arg.Any<bool>(),
                ct: Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<TwitchCustomReward>>([]));
        RewardService sut = new(
            db,
            points,
            TimeProvider.System,
            NullLogger<RewardService>.Instance,
            Substitute.For<IServiceProvider>(),
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Chan,
                        new()
                        {
                            Title = "bound",
                            Cost = 10,
                            Target = target,
                            PipelineId = legacy,
                        },
                        pushToTwitch: false
                    )
                ),
            (target, legacy) =>
                Plain(
                    sut.UpdateAsync(
                        Chan,
                        RowId.ToString(),
                        new() { Target = target, PipelineId = legacy }
                    )
                ),
            Seed(
                db,
                id => new Reward
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Title = "bound",
                    PipelineId = id,
                }
            ),
            Bindings(db.Rewards)
        );
    }

    private static BindingSurface ForChatTrigger(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        ChatTriggerService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Chan,
                        new()
                        {
                            Pattern = "bound",
                            Response = "hi",
                            Target = target,
                            PipelineId = legacy,
                        }
                    )
                ),
            (target, legacy) =>
                Plain(sut.UpdateAsync(Chan, RowId, new() { Target = target, PipelineId = legacy })),
            Seed(
                db,
                id => new ChatTrigger
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Pattern = "bound",
                    MatchType = "contains",
                    Response = "hi",
                    PipelineId = id,
                }
            ),
            Bindings(db.ChatTriggers)
        );
    }

    private static BindingSurface ForChatFilter(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        ChatFilterService sut = new(db, new BindingAccess(guard, user));
        return new(
            (target, _) =>
                Plain(
                    sut.CreateAsync(
                        Channel,
                        new()
                        {
                            FilterType = ChatFilterType.Blocklist,
                            Name = "bound",
                            Action = ChatFilterAction.Delete,
                            Target = target,
                        }
                    )
                ),
            (target, _) => Plain(sut.UpdateAsync(Channel, RowId, new() { Target = target })),
            Seed(
                db,
                id => new ChatFilter
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    FilterType = ChatFilterType.Blocklist,
                    Name = "bound",
                    Action = ChatFilterAction.Delete,
                    PipelineId = id,
                }
            ),
            Bindings(db.ChatFilters)
        );
    }

    private static BindingSurface ForCatalog(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        CatalogService sut = new(
            db,
            Substitute.For<ICurrencyAccountService>(),
            new RecordingEventBus(),
            TimeProvider.System,
            Substitute.For<ICommandInvoker>(),
            NullLogger<CatalogService>.Instance,
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateItemAsync(
                        Channel,
                        new(
                            "bound",
                            null,
                            "pipeline",
                            1,
                            null,
                            true,
                            "Everyone",
                            legacy,
                            0,
                            false,
                            null,
                            null,
                            0,
                            target
                        )
                    )
                ),
            (target, legacy) =>
                Plain(
                    sut.UpdateItemAsync(
                        Channel,
                        RowId,
                        new(
                            null,
                            null,
                            null,
                            null,
                            null,
                            null,
                            legacy,
                            null,
                            null,
                            null,
                            null,
                            null,
                            target
                        )
                    )
                ),
            Seed(
                db,
                id => new CatalogItem
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Name = "bound",
                    NameNormalized = "bound",
                    SinkType = "pipeline",
                    Permission = "Everyone",
                    PipelineId = id,
                }
            ),
            Bindings(db.CatalogItems)
        );
    }

    private static BindingSurface ForWebhook(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .ProtectAsync(
                Arg.Any<string>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult("sealed"));
        ISubjectKeyService keys = Substitute.For<ISubjectKeyService>();
        keys.GetOrCreateSubjectKeyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(RowId));
        InboundWebhookEndpointService sut = new(
            db,
            protector,
            keys,
            new ConfigurationBuilder().Build(),
            TimeProvider.System,
            new RecordingEventBus(),
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Channel,
                        RowId,
                        new()
                        {
                            Name = "bound",
                            Adapter = WebhookAdapterKind.Kofi,
                            VerificationSecret = "made-up",
                            Target = target,
                            TargetPipelineId = legacy,
                        }
                    )
                ),
            (target, legacy) =>
                Plain(
                    sut.UpdateAsync(
                        Channel,
                        RowId,
                        new() { Target = target, TargetPipelineId = legacy }
                    )
                ),
            Seed(
                db,
                id => new InboundWebhookEndpoint
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Name = "bound",
                    Token = "made-up-token",
                    VerificationSecretEnvelope = "sealed",
                    AdapterKind = WebhookAdapterKind.Kofi,
                    TargetPipelineId = id,
                }
            ),
            Bindings(db.InboundWebhookEndpoints)
        );
    }

    private static BindingSurface ForGiveaway(
        AuthDbContext db,
        IActionPermissionGuard guard,
        ICurrentUserService user
    )
    {
        GiveawayService sut = new(
            db,
            Substitute.For<IUnitOfWork>(),
            new RecordingEventBus(),
            Substitute.For<ICurrencyAccountService>(),
            Substitute.For<IGiveawayFulfillment>(),
            Substitute.For<IAgeConsentService>(),
            TimeProvider.System,
            NullLogger<GiveawayService>.Instance,
            new BindingAccess(guard, user)
        );
        return new(
            (target, legacy) =>
                Plain(
                    sut.CreateAsync(
                        Channel,
                        new("bound", "keyword", "!in", PrizePipelineId: legacy, Target: target)
                    )
                ),
            (target, legacy) =>
                Plain(
                    sut.UpdateAsync(
                        Channel,
                        RowId,
                        new("bound", "keyword", "!in", PrizePipelineId: legacy, Target: target)
                    )
                ),
            Seed(
                db,
                id => new NomNomzBot.Domain.Giveaways.Entities.Giveaway
                {
                    Id = RowId,
                    BroadcasterId = Channel,
                    Title = "bound",
                    EntryMode = "keyword",
                    Keyword = "!in",
                    PrizeMode = "announce",
                    PrizePipelineId = id,
                }
            ),
            Bindings(db.Giveaways)
        );
    }
}
