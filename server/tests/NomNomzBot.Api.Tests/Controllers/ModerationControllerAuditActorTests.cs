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

using System.Security.Claims;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;
using ActionResult = NomNomzBot.Application.Abstractions.Pipeline.ActionResult;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the mod-log actor of a ban is the real operator under act-as (the token subject is the impersonated
/// user), and that a normal principal still names itself.
/// </summary>
public sealed class ModerationControllerAuditActorTests
{
    private static readonly string Channel = Guid.NewGuid().ToString();

    private sealed class Harness
    {
        public IModerationService Moderation { get; } = Substitute.For<IModerationService>();
        public IViewerReportService Reports { get; } = Substitute.For<IViewerReportService>();
        public IModerationQueueService Queue { get; } = Substitute.For<IModerationQueueService>();
        public ICommandAction ShoutoutAction { get; } = Substitute.For<ICommandAction>();
        public PipelineExecutionContext? ShoutoutContext { get; private set; }
        public string? CapturedActor { get; set; }
        public ModerationController Controller { get; }

        public Harness(Guid subjectId, ImpersonationContext? impersonation)
        {
            ShoutoutAction.ActionType.Returns("shoutout");
            ShoutoutAction
                .ExecuteAsync(
                    Arg.Do<PipelineExecutionContext>(context => ShoutoutContext = context),
                    Arg.Any<ActionDefinition>()
                )
                .Returns(ActionResult.Success("shoutout sent"));

            ICurrentUserService user = Substitute.For<ICurrentUserService>();
            user.UserId.Returns(subjectId.ToString());
            user.Impersonation.Returns(impersonation);

            Controller = new(
                Moderation,
                Substitute.For<IOperatorNetworkBanService>(),
                Reports,
                Queue,
                Substitute.For<ISharedBanService>(),
                Substitute.For<INetworkNukeService>(),
                Substitute.For<IModerationEscalationService>(),
                user,
                ApiTestDbContext.New(),
                TimeProvider.System,
                Substitute.For<ITwitchModerationApi>(),
                Substitute.For<ITemplateHelperValidator>(),
                Substitute.For<IModerationHistoryService>(),
                Substitute.For<IMassBanConsentService>(),
                [ShoutoutAction],
                Substitute.For<IShoutoutSuggestionService>(),
                Substitute.For<IEventBus>(),
                Substitute.For<IOwnNameSpamRemovalService>()
            )
            {
                ControllerContext = new()
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(
                            new ClaimsIdentity(
                                [new Claim(ClaimTypes.NameIdentifier, subjectId.ToString())],
                                "test"
                            )
                        ),
                    },
                },
            };
        }
    }

    private static Result<T> Stop<T>() => Result.Failure<T>("stop here", "VALIDATION_FAILED");

    /// <summary>
    /// Runs the action once under act-as (the actor handed to the service must be the operator) and once as a
    /// normal principal (it must be the signed-in user). <paramref name="arrange"/> wires the service call that
    /// receives the actor and stores it in <see cref="Harness.CapturedActor"/>.
    /// </summary>
    private static async Task AssertActorAsync(
        Action<Harness> arrange,
        Func<ModerationController, Task> act
    )
    {
        Guid subject = Guid.NewGuid();
        Guid operatorId = Guid.NewGuid();

        Harness actingAs = new(
            subject,
            new ImpersonationContext(operatorId, subject, Guid.NewGuid())
        );
        arrange(actingAs);
        await act(actingAs.Controller);

        Harness normal = new(subject, null);
        arrange(normal);
        await act(normal.Controller);

        Assert.Equal(operatorId.ToString(), actingAs.CapturedActor);
        Assert.Equal(subject.ToString(), normal.CapturedActor);
    }

    [Fact]
    public Task Ban_names_the_operator_not_the_impersonated_subject() =>
        AssertActorAsync(
            harness =>
                harness
                    .Moderation.BanAsync(
                        Arg.Any<string>(),
                        Arg.Any<Guid>(),
                        Arg.Any<string>(),
                        Arg.Any<string?>(),
                        Arg.Do<string?>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<ModerationActionResult>()),
            controller =>
                controller.BanUser(
                    Channel,
                    new BanUserRequest("123", "spam"),
                    CancellationToken.None
                )
        );

    [Fact]
    public Task Delete_rule_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Moderation.DeleteRuleAsync(
                        Arg.Any<string>(),
                        Arg.Any<int>(),
                        Arg.Do<string?>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Result.Success()),
            controller => controller.DeleteRule(Channel, 7, CancellationToken.None)
        );

    [Fact]
    public Task Unban_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Moderation.UnbanAsync(
                        Arg.Any<string>(),
                        Arg.Any<Guid>(),
                        Arg.Any<string>(),
                        Arg.Do<string?>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<ModerationActionResult>()),
            controller =>
                controller.UnbanUser(
                    Channel,
                    "123",
                    Substitute.For<IModerationListService>(),
                    CancellationToken.None
                )
        );

    [Fact]
    public Task Add_user_note_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Moderation.AddUserNoteAsync(
                        Arg.Any<string>(),
                        Arg.Any<string>(),
                        Arg.Any<CreateUserNoteRequest>(),
                        Arg.Do<string?>(actor => harness.CapturedActor = actor),
                        Arg.Any<string>(),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<UserNoteDto>()),
            controller =>
                controller.AddUserNote(
                    Channel,
                    "123",
                    new CreateUserNoteRequest { Content = "watch this one" },
                    CancellationToken.None
                )
        );

    [Fact]
    public Task File_report_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Reports.FileReportAsync(
                        Arg.Any<string>(),
                        Arg.Any<FileViewerReportRequest>(),
                        Arg.Do<string>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<ViewerReportDto>()),
            controller =>
                controller.FileReport(
                    Channel,
                    new FileViewerReportRequest
                    {
                        ReportedTwitchUserId = "123",
                        ReportedUsername = "someone",
                        Reason = "spam",
                    },
                    CancellationToken.None
                )
        );

    [Fact]
    public Task Resolve_report_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Reports.ResolveReportAsync(
                        Arg.Any<string>(),
                        Arg.Any<Guid>(),
                        Arg.Any<string>(),
                        Arg.Do<string>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<ViewerReportDto>()),
            controller =>
                controller.ResolveReport(
                    Channel,
                    Guid.NewGuid(),
                    new ResolveViewerReportRequest { Action = "dismiss" },
                    CancellationToken.None
                )
        );

    [Fact]
    public Task Resolve_automod_queue_item_names_the_operator() =>
        AssertActorAsync(
            harness =>
                harness
                    .Queue.ResolveAsync(
                        Arg.Any<string>(),
                        Arg.Any<Guid>(),
                        Arg.Any<ResolveModerationQueueItemRequest>(),
                        Arg.Do<string>(actor => harness.CapturedActor = actor),
                        Arg.Any<CancellationToken>()
                    )
                    .Returns(Stop<ResolveModerationQueueItemResultDto>()),
            controller =>
                controller.ResolveAutoModQueueItem(
                    Channel,
                    Guid.NewGuid(),
                    new ResolveModerationQueueItemRequest { Action = "deny" },
                    CancellationToken.None
                )
        );

    [Fact]
    public async Task Shoutout_runs_as_the_operator_in_both_actor_fields_under_act_as()
    {
        Guid subject = Guid.NewGuid();
        Guid operatorId = Guid.NewGuid();
        Harness harness = new(
            subject,
            new ImpersonationContext(operatorId, subject, Guid.NewGuid())
        );

        await harness.Controller.Shoutout(
            Channel,
            new ModerationController.ShoutoutRequest("123"),
            CancellationToken.None
        );

        Assert.NotNull(harness.ShoutoutContext);
        Assert.Equal(operatorId.ToString(), harness.ShoutoutContext.TriggeredByUserId);
        Assert.Equal(operatorId, harness.ShoutoutContext.ActorUserId);
    }

    [Fact]
    public async Task Shoutout_for_a_normal_principal_names_the_signed_in_user()
    {
        Guid subject = Guid.NewGuid();
        Harness harness = new(subject, null);

        await harness.Controller.Shoutout(
            Channel,
            new ModerationController.ShoutoutRequest("123"),
            CancellationToken.None
        );

        Assert.NotNull(harness.ShoutoutContext);
        Assert.Equal(subject.ToString(), harness.ShoutoutContext.TriggeredByUserId);
        Assert.Equal(subject, harness.ShoutoutContext.ActorUserId);
    }
}
