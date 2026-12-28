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

using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The journal entries that hold one person. The entries stay, only the person goes out. It reads a fixed range of
/// ids at a time and saves each one, so a stopped run goes on where it was.
/// </summary>
internal sealed class JournalPersonRows
{
    private const int WindowSize = 5_000;

    // What a streamer said out loud belongs to the channel owner; OwnerSpeechRows covers it.
    private const string SpeechType = nameof(VoiceTranscriptHeardEvent);

    // Events with words but without the one who said them: found by the words themselves.
    private static readonly string[] AuthorlessTypes =
    [
        .. typeof(DomainEventBase)
            .Assembly.GetTypes()
            .Where(IsAuthorless)
            .Select(type => type.Name),
    ];

    private static readonly MethodInfo ContainsMethod = typeof(string).GetMethod(
        nameof(string.Contains),
        [typeof(string)]
    )!;

    private static readonly MethodInfo ToLowerMethod = typeof(string).GetMethod(
        nameof(string.ToLower),
        Type.EmptyTypes
    )!;

    private readonly DbContext _db;
    private readonly JournalPerson _person;
    private readonly IEventPayloadProtector _protector;
    private readonly HashSet<Guid> _ownKeys;
    private readonly Dictionary<Guid, string> _providers;

    private JournalPersonRows(
        DbContext db,
        JournalPerson person,
        IEventPayloadProtector protector,
        HashSet<Guid> ownKeys,
        Dictionary<Guid, string> providers
    )
    {
        _db = db;
        _person = person;
        _protector = protector;
        _ownKeys = ownKeys;
        _providers = providers;
    }

    /// <summary>Reads who the person is. Call it before the profile and the accounts are cleared.</summary>
    public static async Task<JournalPersonRows> LoadAsync(
        DbContext db,
        User user,
        IReadOnlyList<PersonAccount> accounts,
        IEventPayloadProtector protector,
        IReadOnlyList<Guid> ownKeys,
        CancellationToken cancellationToken
    )
    {
        List<UserIdentity> identities = await db.Set<UserIdentity>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(identity => identity.UserId == user.Id)
            .ToListAsync(cancellationToken);
        List<string?> names =
        [
            .. identities.SelectMany(identity =>
                new[] { identity.ProviderUsername, identity.ProviderDisplayName }
            ),
        ];
        if (ErasureService.HoldsProfile(user))
            names.AddRange([user.Username, user.DisplayName, user.NickName]);
        Dictionary<Guid, string> providers = await db.Set<Channel>()
            .IgnoreQueryFilters()
            .Select(channel => new { channel.Id, channel.Provider })
            .ToDictionaryAsync(row => row.Id, row => row.Provider, cancellationToken);
        return new(db, new(user.Id, accounts, names), protector, [.. ownKeys], providers);
    }

    /// <summary>How many entries an erasure would change.</summary>
    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        long head = await HeadAsync(cancellationToken);
        await LearnAsync(0, head, cancellationToken);
        int count = 0;
        await foreach (
            List<EventJournal> rows in WindowsAsync(0, head, Holding(), false, cancellationToken)
        )
        foreach (EventJournal row in rows)
            count += await EraseAsync(row, cancellationToken) ? 1 : 0;
        return count;
    }

    /// <summary>
    /// Cleans the entries after <paramref name="from"/>. The entries with an id go last: they give the old names,
    /// so a run that stopped halfway can learn them again.
    /// </summary>
    public async Task<JournalSweep> EraseAsync(long from, CancellationToken cancellationToken)
    {
        long head = await HeadAsync(cancellationToken);
        await LearnAsync(from, head, cancellationToken);
        int count = 0;
        foreach (bool withId in new[] { false, true })
        {
            await foreach (
                List<EventJournal> rows in WindowsAsync(
                    from,
                    head,
                    Holding(),
                    true,
                    cancellationToken
                )
            )
            {
                foreach (EventJournal row in rows.Where(row => HoldsId(row) == withId))
                    count += await EraseAsync(row, cancellationToken) ? 1 : 0;
                await _db.SaveChangesAsync(cancellationToken);
                rows.ForEach(row => _db.Entry(row).State = EntityState.Detached);
            }
        }
        // One range back: an entry with a lower id can still have been on its way in.
        return new(count, Math.Max(0, head - WindowSize));
    }

    private async Task<long> HeadAsync(CancellationToken cancellationToken) =>
        await _db.Set<EventJournal>()
            .IgnoreQueryFilters()
            .MaxAsync(row => (long?)row.Id, cancellationToken)
        ?? 0;

    private async Task LearnAsync(long from, long head, CancellationToken cancellationToken)
    {
        await foreach (
            List<EventJournal> rows in WindowsAsync(
                from,
                head,
                HoldingId(),
                false,
                cancellationToken
            )
        )
        foreach (EventJournal row in rows.Where(row => !row.PayloadIsEncrypted))
            EraserFor(row).Learn(row.Payload);
    }

    private async IAsyncEnumerable<List<EventJournal>> WindowsAsync(
        long from,
        long head,
        Expression<Func<EventJournal, bool>> wanted,
        bool isTracked,
        [EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        for (long start = from; start < head; start += WindowSize)
        {
            long after = start;
            long until = Math.Min(start + WindowSize, head);
            yield return await _db.Set<EventJournal>()
                .IgnoreQueryFilters()
                .AsTracking(
                    isTracked ? QueryTrackingBehavior.TrackAll : QueryTrackingBehavior.NoTracking
                )
                .Where(row => row.Id > after && row.Id <= until && row.EventType != SpeechType)
                .Where(wanted)
                .OrderBy(row => row.Id)
                .ToListAsync(cancellationToken);
        }
    }

    private async Task<bool> EraseAsync(EventJournal row, CancellationToken cancellationToken)
    {
        // The payload under the person's own key dies with that key. Told by the key: an earlier sweep already
        // took the actor out, and opening the row then would store it as plain text.
        bool isOwnSealed = row.SubjectKeyId is { } keyId && _ownKeys.Contains(keyId);
        bool changed = !isOwnSealed && await ErasePayloadAsync(row, cancellationToken);
        if (row.ActorUserId == _person.UserId)
        {
            row.ActorUserId = null;
            changed = true;
        }
        if (row.OnBehalfOfUserId == _person.UserId)
        {
            row.OnBehalfOfUserId = null;
            changed = true;
        }
        if (
            row.ActorExternalUserId is { } actorId
            && _person.IdsAt(MomentOf(row), row.ActorProvider).Contains(actorId)
        )
        {
            row.ActorExternalUserId = null;
            changed = true;
        }
        return changed;
    }

    private async Task<bool> ErasePayloadAsync(
        EventJournal row,
        CancellationToken cancellationToken
    )
    {
        if (!row.PayloadIsEncrypted)
        {
            string? cleaned = EraserFor(row).Erase(row.Payload);
            row.Payload = cleaned ?? row.Payload;
            return cleaned is not null;
        }

        // Unreadable means its key is gone, so nobody can read the person in it either.
        Result<string> opened = await _protector.UnprotectAsync(
            EventJournalService.Map(row),
            cancellationToken
        );
        if (opened.IsFailure || EraserFor(row).Erase(opened.Value) is not { } payload)
            return false;

        Result<ProtectedPayload> resealed = await _protector.ProtectAsync(
            new(
                row.EventId,
                row.BroadcasterId,
                row.EventType,
                row.EventVersion,
                row.Source,
                payload,
                row.Metadata,
                row.OccurredAt,
                ActorUserId: row.ActorUserId
            ),
            cancellationToken
        );
        if (resealed.IsFailure)
            throw new InvalidOperationException(resealed.ErrorMessage);
        row.Payload = resealed.Value.PayloadJson;
        row.PayloadIsEncrypted = resealed.Value.IsEncrypted;
        row.SubjectKeyId = resealed.Value.SubjectKeyId;
        return true;
    }

    private JournalPayloadEraser EraserFor(EventJournal row) => new(_person, MomentOf(row));

    private JournalMoment MomentOf(EventJournal row) =>
        new(
            row.BroadcasterId,
            _providers.GetValueOrDefault(
                row.BroadcasterId ?? Guid.Empty,
                AuthEnums.Platform.Twitch
            ),
            row.OccurredAt
        );

    private bool HoldsId(EventJournal row) =>
        row.ActorUserId == _person.UserId
        || _person.AllIds.Any(id => row.Payload.Contains(id, StringComparison.Ordinal));

    private Expression<Func<EventJournal, bool>> HoldingId()
    {
        Guid userId = _person.UserId;
        List<string> ids = [.. _person.AllIds];
        return Either(
            row =>
                row.ActorUserId == userId
                || row.OnBehalfOfUserId == userId
                || (row.ActorExternalUserId != null && ids.Contains(row.ActorExternalUserId)),
            row => row.Payload,
            ids,
            []
        );
    }

    private Expression<Func<EventJournal, bool>> Holding() =>
        Either(
            row => row.PayloadIsEncrypted || AuthorlessTypes.Contains(row.EventType),
            row => row.Payload,
            [.. _person.AllIds, .. _person.Names],
            [.. _person.Names.Select(name => name.ToLowerInvariant())],
            HoldingId()
        );

    /// <summary>One condition: the first, or a text in the payload, or a lower-case text in it, or the last.</summary>
    private static Expression<Func<EventJournal, bool>> Either(
        Expression<Func<EventJournal, bool>> first,
        Expression<Func<EventJournal, string>> payload,
        IReadOnlyList<string> texts,
        IReadOnlyList<string> lowerTexts,
        Expression<Func<EventJournal, bool>>? last = null
    )
    {
        ParameterExpression row = payload.Parameters[0];
        Expression lowered = Expression.Call(payload.Body, ToLowerMethod);
        IEnumerable<Expression> conditions =
        [
            BodyFor(first, row),
            .. texts.Select(text => Holds(payload.Body, text)),
            .. lowerTexts.Select(text => Holds(lowered, text)),
        ];
        if (last is not null)
            conditions = conditions.Append(BodyFor(last, row));
        return Expression.Lambda<Func<EventJournal, bool>>(
            conditions.Aggregate(Expression.OrElse),
            row
        );
    }

    private static Expression BodyFor(
        Expression<Func<EventJournal, bool>> condition,
        ParameterExpression row
    ) => new ParameterSwap(condition.Parameters[0], row).Visit(condition.Body);

    // Read through a member, so the text travels as a query parameter.
    private static MethodCallExpression Holds(Expression column, string text) =>
        Expression.Call(
            column,
            ContainsMethod,
            Expression.Property(Expression.Constant(new Needle(text)), nameof(Needle.Text))
        );

    private static bool IsAuthorless(Type type)
    {
        if (type.IsAbstract || !typeof(DomainEventBase).IsAssignableFrom(type))
            return false;
        List<string> names =
        [
            .. type.GetProperties()
                .Select(property => property.Name)
                .Where(name => name != nameof(DomainEventBase.BroadcasterId)),
        ];
        return names.Exists(name => JournalField.IsText(name) && !JournalField.IsFact(name))
            && names
                .Select(name => JournalField.IdGroupOf(name) ?? JournalField.NameGroupOf(name))
                .OfType<string>()
                .All(JournalPeople.IsBystander);
    }

    private sealed record Needle(string Text);

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == from ? to : node;
    }
}

/// <summary>How many entries a sweep cleaned, and after which id the next one must look again.</summary>
internal sealed record JournalSweep(int Rows, long Through);
