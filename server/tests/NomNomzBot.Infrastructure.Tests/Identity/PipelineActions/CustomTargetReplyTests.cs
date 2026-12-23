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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity.PipelineActions;

/// <summary>
/// A step with its own <c>target_variable</c> names that person in its reply and never gives them the name of
/// the person who was mentioned.
/// </summary>
public sealed class CustomTargetReplyTests
{
    private const string OwnerTwitchId = "1000";
    private const string MentionedTwitchId = "2000";
    private const string ChosenTwitchId = "3000";

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000f00");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-000000000f01");
    private static readonly Guid Chosen = Guid.Parse("0192a000-0000-7000-8000-000000000f02");

    private readonly IUserService _users = Substitute.For<IUserService>();
    private readonly IRoleResolver _roles = Substitute.For<IRoleResolver>();
    private readonly IPermitService _permits = Substitute.For<IPermitService>();
    private readonly ICommunityStandingService _standings =
        Substitute.For<ICommunityStandingService>();

    public CustomTargetReplyTests()
    {
        _users
            .GetOrCreateAsync(
                OwnerTwitchId,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Dto(Owner, "owner", "Owner")));
        _users
            .GetOrCreateByPlatformIdAsync(
                ChosenTwitchId,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Dto(Chosen, "chosen", "Chosen_Person")));
        _roles
            .ResolveEffectiveLevelAsync(Owner, Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(40));
        _roles
            .HasCapabilityAsync(Owner, Channel, "permit:issue", Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        _standings
            .SetManualStandingAsync(
                Channel,
                Chosen,
                Arg.Any<CommunityStanding>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _standings
            .RemoveManualStandingAsync(Channel, Chosen, Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        _permits
            .GrantRoleAsync(
                Channel,
                Chosen,
                ManagementRole.Moderator,
                Owner,
                Arg.Any<DateTime?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new PermitGrantDto(
                        Guid.Empty,
                        Chosen,
                        "chosen",
                        PermitGrantType.Role,
                        ManagementRole.Moderator,
                        CapabilityActionKey: null,
                        Owner,
                        ExpiresAt: null,
                        RevokedAt: null,
                        Reason: null,
                        DateTime.UnixEpoch
                    )
                )
            );
        _permits
            .RevokeAsync(Channel, Chosen, Arg.Any<string?>(), Owner, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
    }

    [Theory]
    [InlineData("permit", "Granted Moderator to Chosen_Person.")]
    [InlineData("unpermit", "Revoked all permits from Chosen_Person.")]
    [InlineData("whitelist", "Granted vip to Chosen_Person.")]
    [InlineData("unwhitelist", "Removed Chosen_Person's override.")]
    public async Task The_reply_names_the_person_the_step_acted_on(string step, string reply)
    {
        ActionResult result = await Step(step).ExecuteAsync(Context(), Action(step));

        result.Output.Should().Be(reply);
        await _users
            .DidNotReceive()
            .GetOrCreateAsync(
                ChosenTwitchId,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    private ICommandAction Step(string type) =>
        type switch
        {
            "permit" => new PermitAction(_permits, _users, _roles, TimeProvider.System),
            "unpermit" => new UnpermitAction(_permits, _users, _roles),
            "whitelist" => new WhitelistAction(_standings, _users, _roles),
            _ => new UnwhitelistAction(_standings, _users, _roles),
        };

    private static ActionDefinition Action(string type)
    {
        Dictionary<string, JsonElement> parameters = new()
        {
            ["target_variable"] = JsonSerializer.SerializeToElement("raid.id"),
        };
        if (type == "permit")
            parameters["role_or_capability"] = JsonSerializer.SerializeToElement("moderator");
        if (type == "whitelist")
            parameters["standing"] = JsonSerializer.SerializeToElement("vip");

        return new() { Type = type, Parameters = parameters };
    }

    private static PipelineExecutionContext Context()
    {
        PipelineExecutionContext context = new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = OwnerTwitchId,
            TriggeredByDisplayName = "Owner",
            MessageId = "m1",
            RawMessage = "!cmd",
        };
        context.Variables["target.id"] = MentionedTwitchId;
        context.Variables["target.name"] = "mentioned";
        context.Variables["target.display"] = "Mentioned";
        context.Variables["target"] = "mentioned";
        context.Variables["raid.id"] = ChosenTwitchId;
        return context;
    }

    private static UserDto Dto(Guid id, string login, string display) =>
        new(id.ToString(), login, display, null, null, default, default);
}
