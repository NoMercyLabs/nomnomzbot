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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Builtins;
using NomNomzBot.Infrastructure.Identity.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the two ways to permit from chat, the <c>!permit</c>/<c>!unpermit</c> commands and the
/// <c>permit</c>/<c>unpermit</c> pipeline steps, against the real <see cref="PermitService"/> and
/// <see cref="RoleResolver"/>: what the person may do afterwards and what is stored.
/// </summary>
public sealed class PermitPathsTests
{
    private const string Command = "command";
    private const string Pipeline = "pipeline";
    private const string OwnerTwitchId = "tw-owner";
    private const string EditorTwitchId = "tw-editor";
    private const string TargetTwitchId = "tw-target";

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e00");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-000000000e01");
    private static readonly Guid Editor = Guid.Parse("0192a000-0000-7000-8000-000000000e02");
    private static readonly Guid Target = Guid.Parse("0192a000-0000-7000-8000-000000000e03");
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Command)]
    [InlineData(Pipeline)]
    public async Task Nobody_is_made_a_second_Broadcaster_not_even_by_the_owner(string path)
    {
        World world = await World.CreateAsync();

        string reply = await world.PermitAsync(path, OwnerTwitchId, "broadcaster");

        reply.Should().Contain("reserved for the channel owner");
        world.Db.PermitGrants.Should().BeEmpty();
        (await world.LevelAsync(Target)).Should().Be(0);
    }

    [Theory]
    [InlineData(Command)]
    [InlineData(Pipeline)]
    public async Task A_role_goes_no_higher_than_the_giver(string path)
    {
        World world = await World.CreateAsync();

        await world.PermitAsync(path, EditorTwitchId, "editor");
        (await world.LevelAsync(Target)).Should().Be(30);
        await world.UnpermitAsync(path, OwnerTwitchId, "editor");

        world.EditorMembership.ManagementRole = ManagementRole.Moderator;
        world.EditorMembership.LevelValue = 10;
        world.AddCapability(Editor, "permit:issue");
        await world.Db.SaveChangesAsync();
        await world.PermitAsync(path, EditorTwitchId, "editor");

        (await world.LevelAsync(Target)).Should().Be(0);
    }

    [Theory]
    [InlineData(Command)]
    [InlineData(Pipeline)]
    public async Task A_capability_the_giver_does_not_hold_is_not_given(string path)
    {
        World world = await World.CreateAsync();

        await world.PermitAsync(path, EditorTwitchId, "test:owner-only");
        (await world.HoldsAsync(Target, "test:owner-only")).Should().BeFalse();

        await world.PermitAsync(path, OwnerTwitchId, "test:owner-only");
        (await world.HoldsAsync(Target, "test:owner-only")).Should().BeTrue();
    }

    [Theory]
    [InlineData(Command, "mod", 10)]
    [InlineData(Command, "moderator", 10)]
    [InlineData(Command, "supermod", 20)]
    [InlineData(Command, "leadmod", 20)]
    [InlineData(Command, "leadmoderator", 20)]
    [InlineData(Command, "editor", 30)]
    [InlineData(Pipeline, "mod", 10)]
    [InlineData(Pipeline, "moderator", 10)]
    [InlineData(Pipeline, "supermod", 20)]
    [InlineData(Pipeline, "leadmod", 20)]
    [InlineData(Pipeline, "leadmoderator", 20)]
    [InlineData(Pipeline, "editor", 30)]
    public async Task The_word_that_gives_a_role_takes_it_back(string path, string word, int level)
    {
        World world = await World.CreateAsync();

        await world.PermitAsync(path, OwnerTwitchId, word);
        (await world.LevelAsync(Target)).Should().Be(level);

        await world.UnpermitAsync(path, OwnerTwitchId, word);

        (await world.LevelAsync(Target)).Should().Be(0);
        world.Db.PermitGrants.Should().OnlyContain(grant => grant.RevokedAt != null);
    }

    [Theory]
    [InlineData(Command, "mod")]
    [InlineData(Command, "nonsense")]
    [InlineData(Command, null)]
    [InlineData(Pipeline, "mod")]
    [InlineData(Pipeline, "nonsense")]
    [InlineData(Pipeline, null)]
    public async Task Taking_back_what_was_never_given_says_so(string path, string? word)
    {
        World world = await World.CreateAsync();

        string reply = await world.UnpermitAsync(path, OwnerTwitchId, word);

        reply.Should().Contain("no permit to take back");
    }

    [Theory]
    [InlineData(Command, "editor", null)]
    [InlineData(Command, "editor", "600")]
    [InlineData(Command, "test:editor-only", null)]
    [InlineData(Command, "test:editor-only", "600")]
    [InlineData(Pipeline, "editor", null)]
    [InlineData(Pipeline, "test:editor-only", null)]
    public async Task A_temporary_giver_cannot_give_longer_than_their_own_access(
        string path,
        string word,
        string? minutes
    )
    {
        World world = await World.CreateAsync();
        DateTime end = Now.UtcDateTime.AddHours(1);
        await world.MakeEditorTemporaryAsync(end);

        string reply = await world.PermitAsync(path, EditorTwitchId, $"{word} {minutes}".Trim());

        reply.Should().Contain("1h").And.Contain("your own access ends");
        world.GivenToTarget().ExpiresAt.Should().Be(end);
        world.Clock.Advance(TimeSpan.FromMinutes(61));
        (await world.LevelAsync(Target)).Should().Be(0);
        (await world.HoldsAsync(Target, "test:editor-only")).Should().BeFalse();
    }

    [Fact]
    public async Task A_shorter_permit_keeps_its_own_end()
    {
        World world = await World.CreateAsync();
        await world.MakeEditorTemporaryAsync(Now.UtcDateTime.AddHours(1));

        string reply = await world.PermitAsync(Command, EditorTwitchId, "editor 30");

        reply.Should().NotContain("your own access ends");
        world.GivenToTarget().ExpiresAt.Should().Be(Now.UtcDateTime.AddMinutes(30));
    }

    [Fact]
    public async Task A_lasting_giver_is_not_limited()
    {
        World world = await World.CreateAsync();

        await world.PermitAsync(Command, EditorTwitchId, "editor");

        world.GivenToTarget().ExpiresAt.Should().BeNull();
    }

    [Fact]
    public async Task The_longest_of_the_givers_sources_counts()
    {
        World world = await World.CreateAsync();
        await world.MakeEditorTemporaryAsync(Now.UtcDateTime.AddHours(1));
        world.AddRole(Editor, ManagementRole.Editor, Now.UtcDateTime.AddHours(3));
        await world.Db.SaveChangesAsync();

        await world.PermitAsync(Command, EditorTwitchId, "editor");

        world.GivenToTarget().ExpiresAt.Should().Be(Now.UtcDateTime.AddHours(3));
    }

    [Fact]
    public async Task A_temporary_right_to_permit_limits_a_lasting_role()
    {
        World world = await World.CreateAsync();
        DateTime end = Now.UtcDateTime.AddHours(2);
        world.EditorMembership.ManagementRole = ManagementRole.Moderator;
        world.EditorMembership.LevelValue = 10;
        world.AddCapability(Editor, "permit:issue", end);
        await world.Db.SaveChangesAsync();

        await world.PermitAsync(Command, EditorTwitchId, "moderator");

        world.GivenToTarget().ExpiresAt.Should().Be(end);
    }

    private sealed class World
    {
        private readonly RoleResolver _resolver;
        private readonly PermitBuiltin _permitCommand;
        private readonly UnpermitBuiltin _unpermitCommand;
        private readonly PermitAction _permitStep;
        private readonly UnpermitAction _unpermitStep;

        public AuthDbContext Db { get; } = AuthTestBuilder.NewContext();

        public Domain.Identity.Entities.ChannelMembership EditorMembership { get; } =
            new()
            {
                BroadcasterId = Channel,
                UserId = Editor,
                ManagementRole = ManagementRole.Editor,
                LevelValue = 30,
                Source = MembershipSource.BotGrant,
                GrantedAt = Now.UtcDateTime,
            };

        public FakeTimeProvider Clock { get; } = new(Now);

        public PermitGrant GivenToTarget() =>
            Db.PermitGrants.Single(grant => grant.UserId == Target);

        public void AddRole(Guid userId, ManagementRole role, DateTime expiresAt) =>
            Db.PermitGrants.Add(
                new()
                {
                    BroadcasterId = Channel,
                    UserId = userId,
                    GrantType = PermitGrantType.Role,
                    GrantedRole = role,
                    GrantedByUserId = Owner,
                    ExpiresAt = expiresAt,
                }
            );

        public async Task MakeEditorTemporaryAsync(DateTime end)
        {
            Db.ChannelMemberships.Remove(EditorMembership);
            AddRole(Editor, ManagementRole.Editor, end);
            await Db.SaveChangesAsync();
        }

        private World()
        {
            FakeTimeProvider clock = Clock;
            _resolver = new(
                Db,
                clock,
                Substitute.For<IActAsMembershipOverlay>(),
                Substitute.For<IViewAsScope>()
            );
            PermitService permits = new(Db, _resolver, new RecordingEventBus(), clock);

            IUserService users = Substitute.For<IUserService>();
            Known(users, OwnerTwitchId, Owner);
            Known(users, EditorTwitchId, Editor);
            Known(users, TargetTwitchId, Target);

            ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
            twitchUsers
                .GetUsersByLoginsAsync(
                    Arg.Any<IReadOnlyList<string>>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(
                    Result.Success<IReadOnlyList<TwitchUser>>([
                        new(TargetTwitchId, "someone", "Someone", "", "", "", "", "", 0, Now),
                    ])
                );

            _permitCommand = new(
                permits,
                users,
                _resolver,
                twitchUsers,
                clock,
                TestBuiltinComposer.Create(),
                TestMentionTargets.LoginsOnly(),
                Substitute.For<IMusicService>()
            );
            _unpermitCommand = new(
                permits,
                users,
                _resolver,
                twitchUsers,
                TestBuiltinComposer.Create(),
                TestMentionTargets.LoginsOnly()
            );
            _permitStep = new(permits, users, _resolver, clock);
            _unpermitStep = new(permits, users, _resolver);
        }

        public static async Task<World> CreateAsync()
        {
            World world = new();
            world.Db.Channels.Add(
                new()
                {
                    Id = Channel,
                    OwnerUserId = Owner,
                    TwitchChannelId = "12345",
                    Name = "owned",
                    NameNormalized = "owned",
                    IsOnboarded = true,
                }
            );
            world.Db.ChannelMemberships.Add(world.EditorMembership);
            world.AddAction("permit:issue", 30);
            world.AddAction("test:owner-only", 40);
            world.AddAction("test:editor-only", 30);
            await world.Db.SaveChangesAsync();
            return world;
        }

        public void AddCapability(Guid userId, string actionKey, DateTime? expiresAt = null) =>
            Db.PermitGrants.Add(
                new()
                {
                    BroadcasterId = Channel,
                    UserId = userId,
                    GrantType = PermitGrantType.Capability,
                    ActionDefinitionId = Db
                        .ActionDefinitions.Single(action => action.ActionKey == actionKey)
                        .Id,
                    GrantedByUserId = Owner,
                    ExpiresAt = expiresAt,
                }
            );

        public async Task<int> LevelAsync(Guid userId) =>
            (await _resolver.ResolveEffectiveLevelAsync(userId, Channel)).Value;

        public async Task<bool> HoldsAsync(Guid userId, string actionKey) =>
            (await _resolver.HasCapabilityAsync(userId, Channel, actionKey)).Value;

        public async Task<string> PermitAsync(string path, string byTwitchId, string word) =>
            path switch
            {
                Command => (
                    await _permitCommand.ExecuteAsync(ChatContext(byTwitchId, $"@someone {word}"))
                ).Value,
                _ => TextOf(
                    await _permitStep.ExecuteAsync(
                        StepContext(byTwitchId, word),
                        new() { Type = "permit" }
                    )
                ),
            };

        public async Task<string> UnpermitAsync(string path, string byTwitchId, string? word) =>
            path switch
            {
                Command => (
                    await _unpermitCommand.ExecuteAsync(ChatContext(byTwitchId, $"@someone {word}"))
                ).Value,
                _ => TextOf(
                    await _unpermitStep.ExecuteAsync(
                        StepContext(byTwitchId, word),
                        new() { Type = "unpermit" }
                    )
                ),
            };

        private static string TextOf(ActionResult result) =>
            result.ErrorMessage ?? result.Output ?? string.Empty;

        private static BuiltinCommandContext ChatContext(string byTwitchId, string args) =>
            new()
            {
                BroadcasterId = Channel,
                TriggeringUserId = byTwitchId,
                TriggeringUserLogin = byTwitchId,
                TriggeringUserDisplayName = byTwitchId,
                RoleLevel = 30,
                Args = args.Trim(),
            };

        private static PipelineExecutionContext StepContext(string byTwitchId, string? word)
        {
            PipelineExecutionContext context = new()
            {
                BroadcasterId = Channel,
                TriggeredByUserId = byTwitchId,
                TriggeredByDisplayName = byTwitchId,
                MessageId = "m1",
                RawMessage = "!permit",
            };
            context.Variables["target.id"] = TargetTwitchId;
            context.Variables["target.display"] = "Someone";
            if (word is not null)
                context.Variables["args.1"] = word;
            return context;
        }

        private void AddAction(string key, int level) =>
            Db.ActionDefinitions.Add(
                new()
                {
                    ActionKey = key,
                    Plane = AuthPlane.Management,
                    DefaultLevel = level,
                    FloorLevel = level,
                    FloorTier = DangerTier.Low,
                    IsGrantableViaPermit = true,
                }
            );

        private static void Known(IUserService users, string twitchId, Guid id) =>
            users
                .GetOrCreateAsync(
                    twitchId,
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(
                    Result.Success(
                        new UserDto(id.ToString(), "user", "User", null, null, default, default)
                    )
                );
    }
}
