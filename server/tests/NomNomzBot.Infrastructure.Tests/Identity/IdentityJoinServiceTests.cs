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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Someone who already has an account signs in with Kick for the first time, so a second person is made. Then
/// they prove the Twitch account of the older person. The production database model with foreign keys on.
/// </summary>
public sealed class IdentityJoinServiceTests : IAsyncLifetime
{
    private const string TwitchId = "1001";
    private const string KickId = "2002";

    private static readonly ExternalIdentityProof OlderAccount = new(
        AuthEnums.Platform.Twitch,
        TwitchId,
        "older",
        DisplayName: "Older",
        AvatarUrl: null,
        ConnectionId: null
    );

    private static readonly AuthContextDto Browser = new(
        AuthEnums.ClientType.Web,
        IpAddress: null,
        UserAgent: "test"
    );

    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly List<Guid> _revoked = [];
    private readonly Guid _older = Guid.CreateVersion7();
    private readonly Guid _newcomer = Guid.CreateVersion7();
    private readonly Guid _channel = Guid.CreateVersion7();
    private RealSchemaStore _store = null!;
    private Guid _newcomerSession;

    private AppDbContext Db => _store.Db;

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task InitializeAsync()
    {
        _store = await RealSchemaStore.OpenAsync("sqlite");
        AddPerson(_older, "older", AuthEnums.Platform.Twitch, TwitchId, Now.AddYears(-1));
        AddPerson(_newcomer, "newcomer", AuthEnums.Platform.Kick, KickId, Now.AddMinutes(-10));
        Db.Channels.Add(
            new()
            {
                Id = _channel,
                OwnerUserId = _older,
                TwitchChannelId = TwitchId,
                ExternalChannelId = TwitchId,
                Name = "older",
                NameNormalized = "older",
                IsOnboarded = true,
            }
        );
        await Db.SaveChangesAsync();
        Result<SessionTokensDto> session = await Sessions()
            .CreateSessionAsync(_newcomer, broadcasterId: null, Browser);
        _newcomerSession = session.Value.SessionId;
    }

    public async Task DisposeAsync() => await _store.DisposeAsync();

    [Theory]
    [InlineData("own channel")]
    [InlineData("role in a channel")]
    [InlineData("answer at arrival")]
    [InlineData("points")]
    [InlineData("chat message")]
    [InlineData("second sign-in")]
    [InlineData("older than an hour")]
    [InlineData("sound clip they made")]
    public async Task A_person_with_anything_of_their_own_is_never_moved(string possession)
    {
        await GiveNewcomerAsync(possession);

        Result<IdentityJoin> join = await JoinAsync();

        join.ErrorCode.Should().Be("TWO_ACCOUNTS");
        (await Db.Users.AsNoTracking().CountAsync()).Should().Be(2);
        UserIdentity kick = await Db
            .UserIdentities.AsNoTracking()
            .SingleAsync(identity => identity.Provider == AuthEnums.Platform.Kick);
        kick.UserId.Should().Be(_newcomer);
        AuthSession session = await Db.AuthSessions.AsNoTracking().SingleAsync();
        session.Id.Should().Be(_newcomerSession, "nobody gets a session of the older person");
        session.RevokedAt.Should().BeNull();
        _revoked.Should().BeEmpty();
    }

    [Fact]
    public async Task An_empty_person_moves_into_the_older_one_and_the_session_is_the_older_person()
    {
        Result<IdentityJoin> join = await JoinAsync();

        join.IsSuccess.Should().BeTrue(join.ErrorMessage);
        AuthResultDto newSession = join.Value.NewSession.Should().BeOfType<AuthResultDto>().Subject;
        newSession.User.Id.Should().Be(_older.ToString());

        User onlyPerson = await Db.Users.AsNoTracking().SingleAsync();
        onlyPerson.Id.Should().Be(_older);
        List<UserIdentity> signIns = await Db
            .UserIdentities.AsNoTracking()
            .OrderBy(identity => identity.Provider)
            .ToListAsync();
        signIns
            .Select(identity => (identity.Provider, identity.UserId, identity.IsPrimary))
            .Should()
            .Equal(
                (AuthEnums.Platform.Kick, _older, false),
                (AuthEnums.Platform.Twitch, _older, true)
            );

        AuthSession session = await Db.AuthSessions.AsNoTracking().SingleAsync();
        session.UserId.Should().Be(_older);
        session.BroadcasterId.Should().Be(_channel, "their own Twitch sign-in opens it too");
        _revoked.Should().Equal([_newcomerSession], "the old access token stops at once");
    }

    private void AddPerson(
        Guid id,
        string name,
        string provider,
        string accountId,
        DateTime createdAt
    )
    {
        Db.Users.Add(
            new()
            {
                Id = id,
                Platform = provider,
                TwitchUserId = provider == AuthEnums.Platform.Twitch ? accountId : null,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
                CreatedAt = createdAt,
            }
        );
        AddSignIn(id, provider, accountId, isPrimary: true, createdAt);
    }

    private void AddSignIn(
        Guid personId,
        string provider,
        string accountId,
        bool isPrimary,
        DateTime linkedAt
    ) =>
        Db.UserIdentities.Add(
            new()
            {
                UserId = personId,
                Provider = provider,
                ProviderUserId = accountId,
                ProviderUsername = "name",
                IsPrimary = isPrimary,
                LinkedAt = linkedAt,
                CreatedAt = linkedAt,
            }
        );

    private async Task GiveNewcomerAsync(string possession)
    {
        User newcomer = await Db.Users.SingleAsync(user => user.Id == _newcomer);
        switch (possession)
        {
            case "own channel":
                Db.Channels.Add(
                    new()
                    {
                        OwnerUserId = _newcomer,
                        Provider = AuthEnums.Platform.Kick,
                        ExternalChannelId = KickId,
                        Name = "newcomer",
                        NameNormalized = "newcomer",
                    }
                );
                break;
            case "role in a channel":
                Db.ChannelMemberships.Add(
                    new()
                    {
                        BroadcasterId = _channel,
                        UserId = _newcomer,
                        ManagementRole = ManagementRole.Moderator,
                        Source = MembershipSource.BotGrant,
                        GrantedAt = Now,
                    }
                );
                break;
            case "answer at arrival":
                newcomer.ArrivalIntent = "viewer";
                break;
            case "points":
                Db.Set<CurrencyAccount>()
                    .Add(
                        new()
                        {
                            BroadcasterId = _channel,
                            ViewerUserId = _newcomer,
                            ViewerTwitchUserId = KickId,
                            Balance = 50,
                        }
                    );
                break;
            case "chat message":
                Db.ChatMessages.Add(ChatLineOfNewcomer());
                break;
            case "second sign-in":
                AddSignIn(_newcomer, AuthEnums.Platform.YouTube, "3003", isPrimary: false, Now);
                break;
            case "older than an hour":
                newcomer.CreatedAt = Now.AddHours(-2);
                break;
            case "sound clip they made":
                Db.Set<SoundClip>().Add(SoundClipMadeByNewcomer());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(possession));
        }
        await Db.SaveChangesAsync();
    }

    private ChatMessage ChatLineOfNewcomer() =>
        new()
        {
            Id = "message-1",
            BroadcasterId = _channel,
            Provider = AuthEnums.Platform.Kick,
            UserId = KickId,
            Username = "newcomer",
            DisplayName = "newcomer",
            UserType = "viewer",
            Message = "hello",
            CreatedAt = Now,
        };

    private SoundClip SoundClipMadeByNewcomer() =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = _channel,
            Name = "horn",
            DisplayName = "Horn",
            StorageKey = "horn.mp3",
            MimeType = "audio/mpeg",
            CreatedByUserId = _newcomer,
        };

    private Task<Result<IdentityJoin>> JoinAsync()
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .IsNetworkBlockedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(false));
        RecordingEventBus events = new();
        IdentityJoinService service = new(
            Db,
            new UnitOfWork(Db),
            new UserIdentityService(Db, Substitute.For<IServiceScopeFactory>(), _clock, events),
            Sessions(),
            Revocation(),
            roles,
            events,
            _clock
        );
        return service.JoinAsync(_newcomer, OlderAccount, Browser);
    }

    private ISessionRevocationService Revocation()
    {
        ISessionRevocationService revocation = Substitute.For<ISessionRevocationService>();
        revocation
            .RevokeAsync(Arg.Do<Guid>(_revoked.Add), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        return revocation;
    }

    private SessionService Sessions()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = "super-secret-key-that-is-at-least-32-bytes-long!",
                    ["Jwt:Issuer"] = "nomnomzbot",
                    ["Jwt:Audience"] = "nomnomzbot",
                }
            )
            .Build();
        return new(
            Db,
            new JwtTokenService(config, _clock),
            Substitute.For<ISessionRevocationService>(),
            new RecordingEventBus(),
            _clock,
            NullLogger<SessionService>.Instance
        );
    }
}
