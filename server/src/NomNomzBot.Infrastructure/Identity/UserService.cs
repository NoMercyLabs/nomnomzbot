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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Analytics;

namespace NomNomzBot.Infrastructure.Identity;

public class UserService : IUserService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IUserIdentityService _identities;
    private readonly TimeProvider _clock;
    private readonly IPlatformIamService _platformIam;

    public UserService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IServiceScopeFactory scopeFactory,
        IUserIdentityService identities,
        TimeProvider clock,
        IPlatformIamService platformIam
    )
    {
        _platformIam = platformIam;
        _db = db;
        _currentUser = currentUser;
        _scopeFactory = scopeFactory;
        _identities = identities;
        _clock = clock;
    }

    public async Task<Result<CurrentUserDto>> GetCurrentUserAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId is null)
            return Errors.NotAuthenticated().ToTyped<CurrentUserDto>();

        if (!Guid.TryParse(_currentUser.UserId, out Guid currentUserId))
            return Errors.NotFound<CurrentUserDto>("User", _currentUser.UserId);

        // Project the raw fields first, then encode the id in C# (below) rather than inside the LINQ
        // projection — OwnedIdCodec.Encode has no SQL translation, and every OTHER owned-id field in the
        // API is wire-encoded via UlidGuidJsonConverter (Guid-typed DTO properties only). This DTO types
        // Id as string, so it bypassed that converter entirely and leaked the raw hyphenated Guid — the
        // one caller-identity field a client can compare against an IAM principal's Guid-typed (thus
        // ULID-encoded) UserId never matched, silently denying every genuine content:read/author/publish
        // holder in AdminContentTab's self-permission gate (S-UX-4 verification, 2026-09-12).
        var row = await _db
            .Users.Where(u => u.Id == currentUserId)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.DisplayName,
                u.ProfileImageUrl,
                u.Color,
                u.BroadcasterType,
                u.IsPlatformPrincipal,
                u.CreatedAt,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Errors.NotFound<CurrentUserDto>("User", _currentUser.UserId);

        // Only a platform-marked person can hold platform keys (the same entry gate the authorization
        // handler applies); everyone else gets an empty list without touching the IAM plane.
        IReadOnlyList<string> platformPermissions = row.IsPlatformPrincipal switch
        {
            true => await _platformIam.GetHeldPermissionsForUserAsync(row.Id, cancellationToken),
            false => [],
        };

        CurrentUserDto user = new(
            OwnedIdCodec.Encode(row.Id),
            row.Username,
            row.DisplayName,
            row.ProfileImageUrl,
            row.Color,
            row.BroadcasterType,
            row.IsPlatformPrincipal,
            row.CreatedAt,
            platformPermissions
        );

        return Result.Success(user);
    }

    public Task<Result<UserDto>> GetOrCreateAsync(
        string platformUserId,
        string username,
        string displayName,
        string provider = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    ) =>
        UpsertAsync(
            platformUserId,
            username,
            displayName,
            provider,
            profileImageUrl: null,
            cancellationToken
        );

    public async Task<Result<UserDto>> GetOrCreateByPlatformIdAsync(
        string platformUserId,
        string provider = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    )
    {
        Result<Guid> resolved = await _identities.ResolveUserAsync(
            provider,
            platformUserId,
            getOrCreate: true,
            cancellationToken
        );
        if (resolved.IsFailure)
            return Result.Failure<UserDto>(
                resolved.ErrorMessage ?? "The user could not be resolved.",
                resolved.ErrorCode
            );

        return await GetAsync(resolved.Value.ToString(), cancellationToken);
    }

    public Task<Result<UserDto>> UpsertTwitchProfileAsync(
        string twitchUserId,
        string login,
        string displayName,
        string? profileImageUrl,
        CancellationToken cancellationToken = default
    ) =>
        UpsertAsync(
            twitchUserId,
            login,
            displayName,
            AuthEnums.Platform.Twitch,
            profileImageUrl,
            cancellationToken
        );

    private async Task<Result<UserDto>> UpsertAsync(
        string platformUserId,
        string username,
        string displayName,
        string provider,
        string? profileImageUrl,
        CancellationToken cancellationToken
    )
    {
        // A replayed event of an erased person has no id left; it must not make a person without one.
        if (string.IsNullOrWhiteSpace(platformUserId))
            return Result.Failure<UserDto>("A platform user id is required.", "VALIDATION_FAILED");

        // Resolve through the platform-agnostic identity table (get-or-create by provider + external id), not a
        // Twitch-only Users lookup — so a chatter on any platform maps to the right User and always gets a
        // UserIdentity row (viewer-identity rule, platform-identity §3.1). The caller's provider names the id's
        // namespace; the resolver reuses a pre-identity user and mints the primary identity when unseen.
        Result<Guid> resolved = await _identities.ResolveUserAsync(
            provider,
            platformUserId,
            getOrCreate: true,
            cancellationToken
        );
        if (resolved.IsFailure)
            return resolved.WithValue<UserDto>(null!);

        Guid userId = resolved.Value;

        // Enrich the user + its identity with the freshest chat profile. A dedicated scope keeps this off the
        // caller's scoped context (e.g. the membership seeder loops over this while other queries run there).
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        User? user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Errors.NotFound<UserDto>("User", userId.ToString());

        if (user.Username != username)
        {
            user.Username = username;
            user.UsernameNormalized = username.ToLowerInvariant();
        }
        if (user.DisplayName != displayName)
            user.DisplayName = displayName;

        // Only a non-empty image overwrites: a re-see without one keeps the stored picture.
        string? image = string.IsNullOrWhiteSpace(profileImageUrl) ? null : profileImageUrl;
        if (image is not null && user.ProfileImageUrl != image)
            user.ProfileImageUrl = image;

        // Replace the resolver's placeholder profile (username = the external id) with the real chat identity.
        await PrimaryIdentityWriter.EnsureAsync(
            db,
            _clock,
            userId,
            provider,
            platformUserId,
            username,
            displayName,
            avatarUrl: image,
            cancellationToken: cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);

        return Result.Success(ToDto(user));
    }

    public async Task<Result<UserProfileDto>> UpdateProfileAsync(
        string userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(userId, out Guid userGuid))
            return Errors.NotFound<UserProfileDto>("User", userId);

        User? user = await _db
            .Users.Include(u => u.Pronoun)
            .FirstOrDefaultAsync(u => u.Id == userGuid, cancellationToken);

        if (user is null)
            return Errors.NotFound<UserProfileDto>("User", userId);

        if (request.DisplayName is not null)
            user.DisplayName = request.DisplayName;

        if (request.PronounId is not null)
        {
            // 0 clears the pronoun; any positive id resolves against the Pronouns table.
            if (request.PronounId == 0)
            {
                user.Pronoun = null;
                user.PronounManualOverride = false;
            }
            else
            {
                Pronoun? pronoun = await _db.Pronouns.FindAsync(
                    [request.PronounId.Value],
                    cancellationToken
                );
                if (pronoun is null)
                    return Errors.NotFound<UserProfileDto>(
                        "Pronoun",
                        request.PronounId.ToString()!
                    );
                user.Pronoun = pronoun;
                user.PronounManualOverride = true;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        return Result.Success(ToProfileDto(user));
    }

    public async Task<Result<PagedList<UserSearchResult>>> SearchAsync(
        string query,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        IQueryable<User> dbQuery = _db.Users.Where(u =>
            u.Username.Contains(query) || u.DisplayName.Contains(query)
        );

        int total = await dbQuery.CountAsync(cancellationToken);

        // The id becomes text after the query: SQL makes it upper case on SQLite and lower case on Postgres.
        var rows = await dbQuery
            .OrderBy(u => u.Username)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.DisplayName,
                u.ProfileImageUrl,
            })
            .ToListAsync(cancellationToken);

        List<UserSearchResult> items =
        [
            .. rows.Select(r => new UserSearchResult(
                r.Id.ToString(),
                r.Username,
                r.DisplayName,
                r.ProfileImageUrl
            )),
        ];

        return Result.Success(
            new PagedList<UserSearchResult>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<UserDto>> GetAsync(
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(userId, out Guid userGuid))
            return Errors.NotFound<UserDto>("User", userId);

        User? user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid, cancellationToken);

        if (user is null)
            return Errors.NotFound<UserDto>("User", userId);

        return Result.Success(ToDto(user));
    }

    public async Task<Result<UserProfileDto>> GetProfileAsync(
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(userId, out Guid userGuid))
            return Errors.NotFound<UserProfileDto>("User", userId);

        User? user = await _db
            .Users.Include(u => u.Pronoun)
            .FirstOrDefaultAsync(u => u.Id == userGuid, cancellationToken);

        if (user is null)
            return Errors.NotFound<UserProfileDto>("User", userId);

        return Result.Success(ToProfileDto(user));
    }

    public async Task<Result<UserStatsDto>> GetStatsAsync(
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(userId, out Guid userGuid))
            return Errors.NotFound<UserStatsDto>("User", userId);

        User? user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userGuid, cancellationToken);

        if (user is null)
            return Errors.NotFound<UserStatsDto>("User", userId);

        // ChatMessage.UserId and WatchStreak.UserId are Twitch platform user IDs, not internal Guids.
        string twitchUserId = user.TwitchUserId!;

        int messageCount = await _db
            .ChatMessages.WrittenByPeople()
            .CountAsync(m => m.UserId == twitchUserId, cancellationToken);

        long watchSeconds = await _db
            .ViewerProfiles.Where(p => p.ViewerUserId == userGuid)
            .SumAsync(p => p.TotalWatchSeconds, cancellationToken);

        int moderatorChannels = await _db.ChannelModerators.CountAsync(
            m => m.UserId == userGuid,
            cancellationToken
        );

        int ownedChannels = await _db.Channels.CountAsync(
            c => c.OwnerUserId == userGuid,
            cancellationToken
        );

        int channelsCount = moderatorChannels + ownedChannels;

        UserStatsDto dto = new(
            messageCount,
            watchSeconds / 3600.0,
            channelsCount,
            0,
            user.CreatedAt,
            user.UpdatedAt,
            true
        );

        return Result.Success(dto);
    }

    public async Task<Result<List<UserChannelAppearanceDto>>> GetUserChannelsAsync(
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(userId, out Guid userGuid))
            return Errors.NotFound<List<UserChannelAppearanceDto>>("User", userId);

        string? twitchUserId = await _db
            .Users.Where(u => u.Id == userGuid)
            .Select(u => u.TwitchUserId)
            .FirstOrDefaultAsync(cancellationToken);

        // Channels the user has sent messages in
        var messageData = await _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.UserId == twitchUserId)
            .GroupBy(m => m.BroadcasterId)
            .Select(g => new
            {
                ChannelId = g.Key,
                MessageCount = g.Count(),
                FirstSeen = g.Min(m => m.CreatedAt),
            })
            .ToListAsync(cancellationToken);

        // Channels where the user is a moderator
        List<Guid> modChannelIds = await _db
            .ChannelModerators.Where(cm => cm.UserId == userGuid)
            .Select(cm => cm.ChannelId)
            .ToListAsync(cancellationToken);

        var watchData = await _db
            .ViewerProfiles.Where(p => p.ViewerUserId == userGuid)
            .GroupBy(p => p.BroadcasterId)
            .Select(g => new { ChannelId = g.Key, Seconds = g.Sum(p => p.TotalWatchSeconds) })
            .ToListAsync(cancellationToken);

        List<Guid> allChannelIds =
        [
            .. messageData
                .Select(c => c.ChannelId)
                .Union(modChannelIds)
                .Union(watchData.Select(w => w.ChannelId))
                .Distinct(),
        ];

        if (allChannelIds.Count == 0)
            return Result.Success(new List<UserChannelAppearanceDto>());

        var channelNames = await _db
            .Channels.Where(c => allChannelIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(cancellationToken);

        List<UserChannelAppearanceDto> result =
        [
            .. channelNames.Select(ch =>
            {
                var msgs = messageData.FirstOrDefault(m => m.ChannelId == ch.Id);
                var watch = watchData.FirstOrDefault(w => w.ChannelId == ch.Id);

                string followDate = (msgs is not null) switch
                {
                    true => msgs.FirstSeen.ToString("yyyy-MM-dd"),
                    false => "N/A",
                };

                string watchTime = WatchTimeFormatter.Format(watch?.Seconds ?? 0);

                return new UserChannelAppearanceDto(
                    ch.Id.ToString(),
                    ch.Id.ToString(),
                    ch.Name,
                    followDate,
                    msgs is not null ? msgs.MessageCount : 0,
                    watchTime
                );
            }),
        ];

        return Result.Success(result);
    }

    private static UserDto ToDto(User u) =>
        new(
            u.Id.ToString(),
            u.Username,
            u.DisplayName,
            u.ProfileImageUrl,
            null,
            u.CreatedAt,
            u.UpdatedAt
        );

    private static UserProfileDto ToProfileDto(User u) =>
        new(
            u.Id.ToString(),
            u.Username,
            u.DisplayName,
            u.ProfileImageUrl,
            null,
            u.Pronoun?.Name,
            u.PronounId,
            u.CreatedAt,
            u.UpdatedAt
        );
}
