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

using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity.Builtins;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity.Builtins;

/// <summary>
/// Proves the zero-config <c>!permit</c>/<c>!unpermit</c> chat surface (BUILD item 24b): a permitted
/// invoker's role token grants a ROLE and a capability token grants a CAPABILITY (with the optional
/// minutes → expiry), an invoker without <c>permit:issue</c> is refused with NO grant made, an unknown
/// @mention fails honestly, and an unselective <c>!unpermit</c> revokes everything.
/// </summary>
public sealed class PermitBuiltinsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");
    private static readonly Guid InvokerGuid = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
    private static readonly Guid TargetGuid = Guid.Parse("0192a000-0000-7000-8000-0000000000b3");
    private static readonly DateTimeOffset Now = new(2026, 7, 11, 18, 0, 0, TimeSpan.Zero);

    private sealed record Harness(
        PermitBuiltin Permit,
        UnpermitBuiltin Unpermit,
        IPermitService Permits,
        IRoleResolver Roles
    );

    private static Harness Build(
        bool mayIssue = true,
        bool targetExists = true,
        bool refuseGrants = false,
        FakeChannelBuiltinReplies? channelReplies = null
    )
    {
        IUserService users = Substitute.For<IUserService>();
        users
            .GetOrCreateAsync(
                "tw-invoker",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Dto(InvokerGuid, "modlogin")));
        users
            .GetOrCreateAsync(
                "tw-target",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Dto(TargetGuid, "someone")));

        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .HasCapabilityAsync(InvokerGuid, Channel, "permit:issue", Arg.Any<CancellationToken>())
            .Returns(Result.Success(mayIssue));

        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        twitchUsers
            .GetUsersByLoginsAsync(
                Arg.Is<IReadOnlyList<string>>(l => l.Contains("someone")),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                targetExists switch
                {
                    true => Result.Success<IReadOnlyList<TwitchUser>>([
                        new("tw-target", "someone", "Someone", "", "", "", "", "", 0, Now),
                    ]),
                    false => Result.Success<IReadOnlyList<TwitchUser>>([]),
                }
            );

        IPermitService permits = Substitute.For<IPermitService>();
        permits
            .GrantRoleAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<ManagementRole>(),
                Arg.Any<Guid>(),
                Arg.Any<DateTime?>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                refuseGrants switch
                {
                    true => Result.Failure<PermitGrantDto>("above your level", "FORBIDDEN"),
                    false => Result.Success(Grant()),
                }
            );
        permits
            .GrantCapabilityAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<DateTime?>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                refuseGrants switch
                {
                    true => Result.Failure<PermitGrantDto>("not delegable", "FORBIDDEN"),
                    false => Result.Success(Grant()),
                }
            );
        permits
            .RevokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string?>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        FakeTimeProvider clock = new(Now);
        return new(
            new(
                permits,
                users,
                roles,
                twitchUsers,
                clock,
                TestBuiltinComposer.Create(channelReplies),
                TestMentionTargets.LoginsOnly(),
                Substitute.For<IMusicService>()
            ),
            new(
                permits,
                users,
                roles,
                twitchUsers,
                TestBuiltinComposer.Create(channelReplies),
                TestMentionTargets.LoginsOnly()
            ),
            permits,
            roles
        );
    }

    private static BuiltinCommandContext Context(string args) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeringUserId = "tw-invoker",
            TriggeringUserLogin = "modlogin",
            TriggeringUserDisplayName = "ModName",
            RoleLevel = 2,
            Args = args,
        };

    [Fact]
    public async Task A_role_token_grants_the_role_with_the_minutes_expiry()
    {
        Harness h = Build();

        Result<string> reply = await h.Permit.ExecuteAsync(Context("@Someone mod 30"));

        reply.Value.Should().Contain("Moderator").And.Contain("Someone");
        await h
            .Permits.Received(1)
            .GrantRoleAsync(
                Channel,
                TargetGuid,
                ManagementRole.Moderator,
                InvokerGuid,
                Now.UtcDateTime.AddMinutes(30),
                "!permit",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_capability_token_grants_the_capability_permanently_when_no_minutes_given()
    {
        Harness h = Build();

        Result<string> reply = await h.Permit.ExecuteAsync(Context("@someone channel:title:write"));

        reply.Value.Should().Contain("channel:title:write");
        await h
            .Permits.Received(1)
            .GrantCapabilityAsync(
                Channel,
                TargetGuid,
                "channel:title:write",
                InvokerGuid,
                null,
                "!permit",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_invoker_without_permit_issue_is_refused_and_nothing_is_granted()
    {
        Harness h = Build(mayIssue: false);

        BuiltinCommandContext context = Context("@someone mod");

        Result<string> reply = await h.Permit.ExecuteAsync(context);

        reply.Value.Should().Contain("permit:issue");
        context.WasRefused.Should().BeTrue();
        await h
            .Permits.DidNotReceiveWithAnyArgs()
            .GrantRoleAsync(
                default,
                default,
                default,
                default,
                default,
                default!,
                Arg.Any<CancellationToken>()
            );
        await h
            .Permits.DidNotReceiveWithAnyArgs()
            .GrantCapabilityAsync(
                default,
                default,
                default!,
                default,
                default,
                default!,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_unknown_mention_fails_honestly_with_no_grant()
    {
        Harness h = Build(targetExists: false);

        Result<string> reply = await h.Permit.ExecuteAsync(Context("@someone mod"));

        reply.Value.Should().Contain("not found");
        await h
            .Permits.DidNotReceiveWithAnyArgs()
            .GrantRoleAsync(
                default,
                default,
                default,
                default,
                default,
                default!,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Unpermit_without_a_selector_revokes_all_grants()
    {
        Harness h = Build();

        Result<string> reply = await h.Unpermit.ExecuteAsync(Context("@someone"));

        reply.Value.Should().Contain("all permits");
        await h
            .Permits.Received(1)
            .RevokeAsync(Channel, TargetGuid, null, InvokerGuid, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unpermit_with_a_selector_revokes_exactly_that_grant()
    {
        Harness h = Build();

        Result<string> reply = await h.Unpermit.ExecuteAsync(
            Context("@someone channel:title:write")
        );

        reply.Value.Should().Contain("channel:title:write");
        await h
            .Permits.Received(1)
            .RevokeAsync(
                Channel,
                TargetGuid,
                "channel:title:write",
                InvokerGuid,
                Arg.Any<CancellationToken>()
            );
    }

    private static PermitGrantDto Grant() =>
        new(
            Guid.CreateVersion7(),
            TargetGuid,
            "someone",
            PermitGrantType.Capability,
            null,
            "channel:title:write",
            InvokerGuid,
            null,
            null,
            "!permit",
            Now.UtcDateTime
        );

    private static UserDto Dto(Guid id, string login) =>
        new(
            Id: id.ToString(),
            Username: login,
            DisplayName: login,
            ProfileImageUrl: null,
            Email: null,
            CreatedAt: DateTime.UnixEpoch,
            LastLoginAt: DateTime.UnixEpoch
        );

    // ─── Reply slots (commands-pipelines.md section 11) ───────────────────────

    [Fact]
    public async Task Permit_WithoutArguments_SpeaksTheUsageSlot()
    {
        Harness h = Build();

        Result<string> reply = await h.Permit.ExecuteAsync(Context("@someone"));

        reply.Value.Should().Be("Usage: !permit @user <role|capability> [minutes]");
    }

    [Fact]
    public async Task An_unknown_mention_names_the_login_in_the_target_not_found_slot()
    {
        Harness h = Build(targetExists: false);

        Result<string> reply = await h.Unpermit.ExecuteAsync(Context("@someone"));

        reply.Value.Should().Be("unpermit: 'someone' was not found on Twitch");
    }

    [Fact]
    public async Task A_refused_capability_grant_speaks_the_capability_denied_slot_with_the_capability()
    {
        Harness h = Build(refuseGrants: true);

        BuiltinCommandContext context = Context("@someone quotes:write");

        Result<string> reply = await h.Permit.ExecuteAsync(context);

        reply
            .Value.Should()
            .Be(
                "You can't permit 'quotes:write' — it must exist, be delegable, and be one you hold yourself."
            );
        context.WasRefused.Should().BeTrue();
    }

    [Fact]
    public async Task A_refused_role_grant_speaks_the_role_too_high_slot()
    {
        Harness h = Build(refuseGrants: true);

        BuiltinCommandContext context = Context("@someone mod");

        Result<string> reply = await h.Permit.ExecuteAsync(context);

        reply.Value.Should().Be("Cannot permit a role above your own level.");
        context.WasRefused.Should().BeTrue();
    }

    [Fact]
    public async Task A_channel_override_of_the_granted_role_slot_replaces_only_that_reply()
    {
        FakeChannelBuiltinReplies own = new FakeChannelBuiltinReplies().Set(
            Channel,
            BuiltinResponseSlots.Permit.Key,
            BuiltinResponseSlots.Permit.GrantedRole,
            "{user} is now {permit.role}, congrats!"
        );
        Harness h = Build(channelReplies: own);

        Result<string> role = await h.Permit.ExecuteAsync(Context("@someone mod"));
        Result<string> capability = await h.Permit.ExecuteAsync(
            Context("@someone channel:title:write")
        );
        Result<string> revoked = await h.Unpermit.ExecuteAsync(Context("@someone"));

        role.Value.Should().Be("Someone is now Moderator, congrats!");
        capability.Value.Should().Be("Granted channel:title:write to Someone.");
        revoked.Value.Should().Be("Revoked all permits from Someone.");
    }

    [Fact]
    public void Permit_and_unpermit_are_always_on_system_commands_whose_settings_stay_the_channels()
    {
        Harness h = Build();
        IBuiltinCommand[] commands = [h.Permit, h.Unpermit];

        foreach (IBuiltinCommand command in commands)
        {
            command.IsAlwaysOn.Should().BeTrue();
            command.IsReserved.Should().BeFalse();
        }
    }
}
