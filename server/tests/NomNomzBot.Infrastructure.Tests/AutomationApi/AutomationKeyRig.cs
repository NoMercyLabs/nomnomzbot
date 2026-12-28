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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Rewards.Pipeline;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// An automation key against the real services, from the key's request to the step that runs, over the real
/// database model. Two steps exist: <see cref="RewardStep"/> and a plain chat step without choices.
/// </summary>
internal sealed class AutomationKeyRig : IDisposable
{
    public const string ChatStep = "send_message";

    private readonly LinkedChannelsDatabase _database = new();
    private readonly HashSet<(Guid Channel, string Right)> _taken = [];
    private readonly ServiceProvider _services;

    public AutomationKeyRig()
    {
        ServiceCollection services = new();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<TimeProvider>(Clock);
        services.AddScoped<CurrentTenantService>();
        services.AddScoped<ICurrentTenantService>(scope =>
            scope.GetRequiredService<CurrentTenantService>()
        );
        services.AddScoped<AppDbContext>(scope =>
            _database.NewRequestContext(scope.GetRequiredService<CurrentTenantService>())
        );
        services.AddScoped<IApplicationDbContext>(scope =>
            scope.GetRequiredService<AppDbContext>()
        );
        services.AddSingleton<ICommandAction>(Step);
        ICommandAction chatStep = Substitute.For<ICommandAction>();
        chatStep.ActionType.Returns(ChatStep);
        chatStep.Category.Returns(new LocalizedText("pipeline.category.chat"));
        chatStep.Description.Returns(new LocalizedText("pipeline.send_message.description"));
        chatStep.Fields.Returns([new("message", PipelineActionFieldKind.Text)]);
        services.AddSingleton(chatStep);
        AddOutsideWorld(services);

        services.AddSingleton<IOutboundSanctionAccessor, OutboundSanctionAccessor>();
        services.AddScoped<AutomationStepAccess>();
        services.AddScoped<IPipelineOptionProvider, RewardOptionProvider>();
        services.AddScoped<IPipelineOptionRegistry, PipelineOptionRegistry>();
        services.AddScoped<IOwnerActionService, OwnerActionService>();
        services.AddScoped<ICommandInvoker>(scope =>
            CommandInvokerRig
                .Build(
                    scope.GetRequiredService<IApplicationDbContext>(),
                    Substitute.For<IPipelineEngine>(),
                    LinkedChannelsDatabase.YouTube,
                    ownerActions: scope.GetRequiredService<IOwnerActionService>()
                )
                .Invoker
        );
        services.AddSingleton<DetachedWork>();
        services.AddScoped<IAutomationCommandService, AutomationCommandService>();
        services.AddScoped<IAutomationStepOptionService, AutomationStepOptionService>();
        _services = services.BuildServiceProvider();
    }

    public RewardStep Step { get; } = new();

    public TimerSignalClock Clock { get; } = new();

    /// <summary>From now on nobody holds this right on this channel.</summary>
    public void Take(Guid channel, string right) => _taken.Add((channel, right));

    /// <summary>Uses a service the way a request of this key does: the key's channel is the tenant.</summary>
    public async Task<T> AsKeyAsync<TService, T>(
        AutomationPrincipal key,
        Func<TService, Task<T>> use
    )
        where TService : notnull
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<CurrentTenantService>()
            .SetTenant(key.BroadcasterId);
        return await use(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<AutomationPrincipal> SaveKeyAsync(
        Guid channel,
        IReadOnlyList<string>? steps = null
    )
    {
        Guid tokenId = Guid.CreateVersion7();
        await using AppDbContext db = _database.NewContext();
        db.AutomationApiTokens.Add(
            new()
            {
                Id = tokenId,
                BroadcasterId = channel,
                Name = $"deck-{tokenId:N}",
                TokenHash = tokenId.ToString("N"),
                TokenPrefix = "nnzb_ak_test",
                CreatedByUserId = LinkedChannelsDatabase.Streamer,
            }
        );
        await db.SaveChangesAsync();
        return new(channel, tokenId, "deck", ["invoke", "read"], AllowedTargets: null)
        {
            AllowedSteps = steps,
        };
    }

    public async Task SaveRewardAsync(Guid channel, string title)
    {
        await using AppDbContext db = _database.NewContext();
        db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channel,
                Title = title,
            }
        );
        await db.SaveChangesAsync();
    }

    public void Dispose()
    {
        _services.Dispose();
        _database.Dispose();
    }

    private void AddOutsideWorld(ServiceCollection services)
    {
        IActionAuthorizationService rights = Substitute.For<IActionAuthorizationService>();
        rights
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(!_taken.Contains((call.ArgAt<Guid>(1), call.ArgAt<string>(2))))
            );
        services.AddSingleton(rights);
        IRateLimiterPartitionStore limiter = Substitute.For<IRateLimiterPartitionStore>();
        limiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(true, 10, TimeSpan.Zero));
        services.AddSingleton(limiter);
        services.AddSingleton(Substitute.For<IEventBus>());
        services.AddSingleton(Substitute.For<IChatProvider>());
        services.AddSingleton(Substitute.For<ITwitchWhispersApi>());
        services.AddSingleton(Substitute.For<IChannelTwitchBotResolver>());
        services.AddSingleton(Substitute.For<IMusicService>());
        services.AddSingleton(Substitute.For<IMusicProviderManageApi>());
        services.AddSingleton(Substitute.For<IObsControlService>());
    }

    /// <summary>A step with a reward field that ends when the test gives its answer.</summary>
    internal sealed class RewardStep : ICommandAction
    {
        public const string Type = "reward_update";

        private int _runs;

        public int Runs => _runs;

        public TaskCompletionSource<ActionResult> Answer { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Set when the step got past its wait, with whether the bot had cancelled it by then.</summary>
        public TaskCompletionSource<bool> Ended { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string ActionType => Type;

        public LocalizedText Category => new("pipeline.category.rewards");

        public LocalizedText Description => new("pipeline.reward_update.description");

        public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
            [new("reward", PipelineActionFieldKind.Reward)];

        public async Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Interlocked.Increment(ref _runs);
            ActionResult answer = await Answer.Task;
            Ended.TrySetResult(ctx.CancellationToken.IsCancellationRequested);
            return answer;
        }
    }

    /// <summary>A clock that tells when somebody starts to wait on it.</summary>
    internal sealed class TimerSignalClock : FakeTimeProvider
    {
        public TaskCompletionSource WaitStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            ITimer timer = base.CreateTimer(callback, state, dueTime, period);
            WaitStarted.TrySetResult();
            return timer;
        }
    }
}
