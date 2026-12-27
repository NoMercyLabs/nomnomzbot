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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Billing.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// Subscription lifecycle (monetization-billing.md §3.1). The reads, the invite/admin <see cref="GrantTierAsync"/>,
/// the local cancel/resume, the inbound Stripe webhook appliers, AND the self-serve
/// <see cref="ChangeTierAsync"/> (Stripe reprice with optional proration) are fully implemented and sync
/// <c>Channels.BillingTierKey</c>. Outbound hosted checkout, the tier reprice, and the self-serve billing portal
/// go through <see cref="IStripeGateway"/> (fail-closed to <c>SERVICE_UNAVAILABLE</c> when Stripe is
/// unconfigured, so self-host is unaffected). (Deferred — documented: webhook idempotency relies on the upsert
/// being state-convergent pending a processed-event store.)
/// </summary>
public sealed class SubscriptionService(
    IApplicationDbContext db,
    IBillingTierService tiers,
    IStripeGateway stripe,
    IConfiguration configuration,
    IEventBus eventBus,
    TimeProvider clock
) : ISubscriptionService
{
    private const string StripeDeferred = "Stripe billing is not configured.";
    private const string PaymentFailed = "invoice.payment_failed";

    /// <summary>How long a plan keeps working after the first failed payment.</summary>
    private const int GraceDays = 7;

    public async Task<Result<SubscriptionDto>> GetSubscriptionAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        bool channelExists = await db.Channels.AnyAsync(c => c.Id == broadcasterId, ct);
        if (!channelExists)
            return Result.Failure<SubscriptionDto>("Channel not found.", "NOT_FOUND");

        Subscription? sub = await FindAsync(broadcasterId, ct);
        return Result.Success(await ToDtoAsync(broadcasterId, sub, ct));
    }

    public async Task<Result<PagedList<InvoiceDto>>> ListInvoicesAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<Invoice> query = db.Invoices.Where(i =>
            i.BroadcasterId == broadcasterId && i.DeletedAt == null
        );
        int total = await query.CountAsync(ct);
        List<Invoice> rows = await query
            .OrderByDescending(i => i.IssuedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<InvoiceDto>(
                [.. rows.Select(ToInvoiceDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<CheckoutSessionDto>> StartCheckoutAsync(
        Guid broadcasterId,
        StartCheckoutRequest request,
        string? publicOrigin = null,
        CancellationToken ct = default
    )
    {
        BillingTier? tier = await db.BillingTiers.FirstOrDefaultAsync(
            t => t.Key == request.TierKey,
            ct
        );
        if (tier is null)
            return Result.Failure<CheckoutSessionDto>("Unknown billing tier.", "NOT_FOUND");
        if (string.IsNullOrWhiteSpace(tier.StripePriceId))
            return Result.Failure<CheckoutSessionDto>(
                "This tier is not purchasable.",
                "VALIDATION_FAILED"
            );

        // The caller-resolved public origin (PublicOriginExtensions.ResolvePublicOrigin) wins over the
        // configured App:BaseUrl, so a tunnel/LAN-reached dashboard bounces back to itself, not loopback.
        string baseUrl =
            (publicOrigin ?? configuration["App:BaseUrl"])?.TrimEnd('/') ?? string.Empty;
        return await stripe.CreateCheckoutSessionAsync(
            tier.StripePriceId,
            broadcasterId.ToString(),
            request.SuccessUrl ?? $"{baseUrl}/billing/success",
            request.CancelUrl ?? $"{baseUrl}/billing/cancel",
            ct
        );
    }

    public async Task<Result<SubscriptionDto>> ChangeTierAsync(
        Guid broadcasterId,
        ChangeTierRequest request,
        CancellationToken ct = default
    )
    {
        BillingTier? tier = await db.BillingTiers.FirstOrDefaultAsync(
            t => t.Key == request.TierKey,
            ct
        );
        if (tier is null)
            return Result.Failure<SubscriptionDto>("Unknown billing tier.", "NOT_FOUND");
        if (!tier.IsPublic || string.IsNullOrWhiteSpace(tier.StripePriceId))
            return Result.Failure<SubscriptionDto>(
                "This tier is not purchasable.",
                "VALIDATION_FAILED"
            );

        // Self-serve tier change only reprices a LIVE Stripe subscription. Grants/invites have no Stripe
        // side to switch, and a channel with no subscription buys via checkout — never a silent free move.
        Subscription? sub = await FindAsync(broadcasterId, ct);
        if (sub is null || string.IsNullOrWhiteSpace(sub.StripeSubscriptionId))
            return Result.Failure<SubscriptionDto>(
                "No active paid subscription to change — start a checkout for this tier instead.",
                "VALIDATION_FAILED"
            );
        if (sub.TierId == tier.Id)
            return Result.Success(await ToDtoAsync(broadcasterId, sub, ct)); // already there — no-op

        // Stripe first (the money side), local second. The plan changes now either way: AtPeriodEnd=false
        // puts the prorated difference on the next invoice; true only charges the new price from the next
        // renewal. The webhook remains the authoritative converger.
        Result switched = await stripe.ChangeSubscriptionPriceAsync(
            sub.StripeSubscriptionId,
            tier.StripePriceId,
            prorate: !request.AtPeriodEnd,
            ct
        );
        if (switched.IsFailure)
            return switched.WithValue<SubscriptionDto>(null!);

        string fromTierKey =
            await db
                .BillingTiers.Where(t => t.Id == sub.TierId)
                .Select(t => t.Key)
                .FirstOrDefaultAsync(ct)
            ?? "";
        sub.TierId = tier.Id;
        await SyncChannelTierAsync(broadcasterId, tier.Key, ct);
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new SubscriptionTierChangedEvent
            {
                BroadcasterId = broadcasterId,
                SubscriptionId = sub.Id,
                FromTierKey = fromTierKey,
                ToTierKey = tier.Key,
                Status = StatusString(sub.Status),
                IsInviteOnlyGrant = false,
            },
            ct
        );
        return Result.Success(await ToDtoAsync(broadcasterId, sub, ct));
    }

    public async Task<Result<SubscriptionDto>> CancelAsync(
        Guid broadcasterId,
        CancelSubscriptionRequest request,
        CancellationToken ct = default
    )
    {
        Subscription? sub = await FindAsync(broadcasterId, ct);
        if (sub is null)
            return Result.Failure<SubscriptionDto>("No active subscription.", "NOT_FOUND");

        // Stripe first: our row says that the plan stops only after Stripe stops charging for it.
        Result<StripePlanStateDto> stopped = await StopChargingAsync(sub, request.AtPeriodEnd, ct);
        if (stopped.IsFailure)
            return stopped.WithValue<SubscriptionDto>(null!);

        (SubscriptionStatus Status, bool CancelAtPeriodEnd) before = (
            sub.Status,
            sub.CancelAtPeriodEnd
        );
        sub.Follow(stopped.Value, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);

        // The event journal keeps the reason, so a reason given on a repeated cancel is published too.
        string? reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (before != (sub.Status, sub.CancelAtPeriodEnd) || reason is not null)
            await eventBus.PublishAsync(
                new SubscriptionCanceledEvent
                {
                    BroadcasterId = broadcasterId,
                    SubscriptionId = sub.Id,
                    AtPeriodEnd = sub.CancelAtPeriodEnd,
                    Reason = reason,
                    EffectiveAt = ToOffset(
                        sub.CancelAtPeriodEnd ? sub.CurrentPeriodEnd : sub.CanceledAt
                    ),
                },
                ct
            );
        return Result.Success(await ToDtoAsync(broadcasterId, sub, ct));
    }

    private async Task<Result<StripePlanStateDto>> StopChargingAsync(
        Subscription sub,
        bool atPeriodEnd,
        CancellationToken ct
    )
    {
        // A gift, an invite or a self-host plan has nothing at Stripe.
        if (sub.IsLocal())
        {
            bool endsLater = atPeriodEnd && sub.Status != SubscriptionStatus.Canceled;
            return Result.Success(
                new StripePlanStateDto(!endsLater, endsLater, ToOffset(LocalPeriodEnd(sub)))
            );
        }

        if (atPeriodEnd)
            return await stripe.SetCancelAtPeriodEndAsync(
                sub.StripeSubscriptionId!,
                cancel: true,
                ct
            );

        return await stripe.CancelNowAsync(sub.StripeSubscriptionId!, ct);
    }

    // A granted plan has no billing period. Without a date a cancel would never take effect, so it runs one more
    // month, the length of a billing period.
    private DateTime LocalPeriodEnd(Subscription sub)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return sub.CurrentPeriodEnd is { } end && end > now ? end : now.AddMonths(1);
    }

    public async Task<Result<SubscriptionDto>> ResumeAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Subscription? sub = await FindAsync(broadcasterId, ct);
        if (sub is null)
            return Result.Failure<SubscriptionDto>("No active subscription.", "NOT_FOUND");
        if (!sub.CancelAtPeriodEnd)
            return Result.Failure<SubscriptionDto>(
                "Subscription is not pending cancellation.",
                "VALIDATION_FAILED"
            );

        if (sub.IsLocal())
        {
            sub.CancelAtPeriodEnd = false;
            sub.CurrentPeriodEnd = null;
        }
        else
        {
            Result<StripePlanStateDto> kept = await stripe.SetCancelAtPeriodEndAsync(
                sub.StripeSubscriptionId!,
                cancel: false,
                ct
            );
            if (kept.IsFailure)
                return kept.WithValue<SubscriptionDto>(null!);
            sub.Follow(kept.Value, clock.GetUtcNow().UtcDateTime);
        }
        await db.SaveChangesAsync(ct);
        if (sub.Status == SubscriptionStatus.Canceled)
            return Result.Failure<SubscriptionDto>(
                "This plan is already over. Choose a plan to start again.",
                "VALIDATION_FAILED"
            );

        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "billing",
                EntityId = sub.Id.ToString(),
                Action = "updated",
            },
            ct
        );
        return Result.Success(await ToDtoAsync(broadcasterId, sub, ct));
    }

    public async Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        Guid broadcasterId,
        string? publicOrigin = null,
        CancellationToken ct = default
    )
    {
        Subscription? sub = await FindAsync(broadcasterId, ct);
        if (sub is null || string.IsNullOrWhiteSpace(sub.StripeSubscriptionId))
            return Result.Failure<BillingPortalDto>(
                "No active Stripe subscription to manage.",
                "NOT_FOUND"
            );

        // The caller-resolved public origin wins over the configured App:BaseUrl (same precedence as
        // StartCheckoutAsync above and every other redirect_uri site — deployment-distribution §6).
        string baseUrl =
            (publicOrigin ?? configuration["App:BaseUrl"])?.TrimEnd('/') ?? string.Empty;
        return await stripe.CreateBillingPortalSessionAsync(
            sub.StripeSubscriptionId,
            $"{baseUrl}/billing",
            ct
        );
    }

    public async Task<Result> ApplyStripeSubscriptionEventAsync(
        StripeSubscriptionEventDto stripeEvent,
        CancellationToken ct = default
    )
    {
        Subscription? sub = await db.Subscriptions.FirstOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeEvent.StripeSubscriptionId,
            ct
        );
        if (sub is null)
            return Result.Success(); // checkout-created sub not present yet — nothing to converge

        SubscriptionStatus from = sub.Status;
        sub.CurrentPeriodStart = stripeEvent.CurrentPeriodStart?.UtcDateTime;
        sub.CurrentPeriodEnd = stripeEvent.CurrentPeriodEnd?.UtcDateTime;
        sub.TrialEndsAt = stripeEvent.TrialEnd?.UtcDateTime;
        sub.CancelAtPeriodEnd = stripeEvent.CancelAtPeriodEnd;
        if (StripePlanStatus.HasEnded(stripeEvent.Status))
            sub.End(clock.GetUtcNow().UtcDateTime);
        else
            sub.Status = StripePlanStatus.Parse(stripeEvent.Status);
        if (from == SubscriptionStatus.PastDue && sub.Status == SubscriptionStatus.Active)
            sub.GracePeriodEndsAt = null;
        await db.SaveChangesAsync(ct);

        await PublishStatusChangeAsync(sub, from, ct);
        return Result.Success();
    }

    private async Task PublishStatusChangeAsync(
        Subscription sub,
        SubscriptionStatus from,
        CancellationToken ct
    )
    {
        if (from == sub.Status)
            return;

        await eventBus.PublishAsync(
            new SubscriptionStatusChangedEvent
            {
                BroadcasterId = sub.BroadcasterId,
                SubscriptionId = sub.Id,
                FromStatus = StatusString(from),
                ToStatus = StatusString(sub.Status),
                TrialEndsAt = ToOffset(sub.TrialEndsAt),
                GracePeriodEndsAt = ToOffset(sub.GracePeriodEndsAt),
            },
            ct
        );
    }

    // Stripe reports every retry as a new failure, so only the first one starts the grace period, and a late
    // report about an invoice that is already paid starts none.
    private void FollowPayment(
        Subscription sub,
        string eventType,
        bool wasPaid,
        InvoiceStatus status
    )
    {
        if (status == InvoiceStatus.Paid)
        {
            sub.GracePeriodEndsAt = null;
            if (sub.Status == SubscriptionStatus.PastDue)
                sub.Status = SubscriptionStatus.Active;
            return;
        }

        bool hadPlan =
            sub.Status
            is SubscriptionStatus.Active
                or SubscriptionStatus.Trialing
                or SubscriptionStatus.PastDue;
        if (eventType == PaymentFailed && hadPlan && !wasPaid)
            sub.GracePeriodEndsAt ??= clock.GetUtcNow().UtcDateTime.AddDays(GraceDays);
    }

    public async Task<Result> ApplyStripeInvoiceEventAsync(
        StripeInvoiceEventDto stripeEvent,
        CancellationToken ct = default
    )
    {
        Subscription? sub = await db.Subscriptions.FirstOrDefaultAsync(
            s => s.StripeSubscriptionId == stripeEvent.StripeSubscriptionId,
            ct
        );
        if (sub is null)
            return Result.Success(); // cannot resolve the tenant without the subscription

        Invoice? invoice = await db.Invoices.FirstOrDefaultAsync(
            i => i.StripeInvoiceId == stripeEvent.StripeInvoiceId,
            ct
        );
        InvoiceStatus status = ParseInvoiceStatus(stripeEvent.Status);
        SubscriptionStatus from = sub.Status;
        bool wasPaid = invoice is { Status: InvoiceStatus.Paid or InvoiceStatus.Refunded };
        FollowPayment(sub, stripeEvent.EventType, wasPaid, status);
        if (invoice is null)
        {
            invoice = new()
            {
                BroadcasterId = sub.BroadcasterId,
                SubscriptionId = sub.Id,
                StripeInvoiceId = stripeEvent.StripeInvoiceId,
                Number = stripeEvent.Number,
                Status = status,
                AmountDueCents = stripeEvent.AmountDueCents,
                AmountPaidCents = stripeEvent.AmountPaidCents,
                Currency = stripeEvent.Currency,
                PeriodStart = stripeEvent.PeriodStart?.UtcDateTime,
                PeriodEnd = stripeEvent.PeriodEnd?.UtcDateTime,
                HostedInvoiceUrl = stripeEvent.HostedInvoiceUrl,
                IssuedAt = stripeEvent.IssuedAt.UtcDateTime,
                PaidAt = stripeEvent.PaidAt?.UtcDateTime,
                // Stripe sends an explicit due_date only on invoices that carry one (e.g. "send invoice"
                // collection); subscription invoices are due at the end of the period they cover.
                DueAt = (stripeEvent.DueAt ?? stripeEvent.PeriodEnd)?.UtcDateTime,
            };
            db.Invoices.Add(invoice);
        }
        else
        {
            invoice.Status = status;
            invoice.AmountPaidCents = stripeEvent.AmountPaidCents;
            invoice.PaidAt = stripeEvent.PaidAt?.UtcDateTime;
            invoice.HostedInvoiceUrl = stripeEvent.HostedInvoiceUrl;
        }
        await db.SaveChangesAsync(ct);
        await PublishStatusChangeAsync(sub, from, ct);

        await eventBus.PublishAsync(
            new InvoicePaymentRecordedEvent
            {
                BroadcasterId = sub.BroadcasterId,
                InvoiceId = invoice.Id,
                Status = StringForInvoice(invoice.Status),
                AmountPaidCents = invoice.AmountPaidCents,
                Currency = invoice.Currency,
            },
            ct
        );
        return Result.Success();
    }

    public async Task<Result<SubscriptionDto>> GrantTierAsync(
        Guid broadcasterId,
        Guid tierId,
        bool isInviteOnlyGrant,
        CancellationToken ct = default
    )
    {
        BillingTier? tier = await db.BillingTiers.FirstOrDefaultAsync(
            t => t.Id == tierId && t.DeletedAt == null,
            ct
        );
        if (tier is null)
            return Result.Failure<SubscriptionDto>("Tier not found.", "NOT_FOUND");

        Subscription? sub = await FindAsync(broadcasterId, ct);
        string fromTierKey = "";
        if (sub is null)
        {
            sub = new() { BroadcasterId = broadcasterId };
            db.Subscriptions.Add(sub);
        }
        else
        {
            BillingTier? old = await db.BillingTiers.FirstOrDefaultAsync(
                t => t.Id == sub.TierId,
                ct
            );
            fromTierKey = old?.Key ?? "";
            // The old plan is over at Stripe; with its id the gift would count as a plan that somebody pays.
            if (sub.Status == SubscriptionStatus.Canceled)
                sub.StripeSubscriptionId = null;
            // The dates of the old plan would end the new grant.
            if (sub.IsLocal())
            {
                sub.CancelAtPeriodEnd = false;
                sub.CurrentPeriodStart = null;
                sub.CurrentPeriodEnd = null;
                sub.GracePeriodEndsAt = null;
            }
        }
        sub.TierId = tierId;
        sub.Status = SubscriptionStatus.Active;
        sub.IsInviteOnlyGrant = isInviteOnlyGrant;

        await SyncChannelTierAsync(broadcasterId, tier.Key, ct);
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new SubscriptionTierChangedEvent
            {
                BroadcasterId = broadcasterId,
                SubscriptionId = sub.Id,
                FromTierKey = fromTierKey,
                ToTierKey = tier.Key,
                Status = StatusString(sub.Status),
                IsInviteOnlyGrant = isInviteOnlyGrant,
            },
            ct
        );
        return Result.Success(await ToDtoAsync(broadcasterId, sub, ct));
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> ListInvoicesForAdminAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        bool channelExists = await db
            .Channels.IgnoreQueryFilters()
            .AnyAsync(c => c.Id == broadcasterId, ct);
        if (!channelExists)
            return Result.Failure<IReadOnlyList<InvoiceDto>>("Channel not found.", "NOT_FOUND");

        // Platform-wide admin read — an operator inspects any tenant's invoices, not just their own.
        List<Invoice> rows = await db
            .Invoices.IgnoreQueryFilters()
            .Where(i => i.BroadcasterId == broadcasterId && i.DeletedAt == null)
            .OrderByDescending(i => i.IssuedAt)
            .ToListAsync(ct);
        return Result.Success<IReadOnlyList<InvoiceDto>>([.. rows.Select(ToInvoiceDto)]);
    }

    public async Task<Result<InvoiceDto>> RefundInvoiceAsync(
        Guid invoiceId,
        Guid? actorAdminId = null,
        CancellationToken ct = default
    )
    {
        // Platform-wide admin action — not scoped to the caller's own tenant, so the tenant query filter
        // must not narrow this lookup.
        Invoice? invoice = await db
            .Invoices.IgnoreQueryFilters()
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.DeletedAt == null, ct);
        if (invoice is null)
            return Result.Failure<InvoiceDto>("Invoice not found.", "NOT_FOUND");
        // Guards against a double refund too: once the first refund below flips this to Refunded, a
        // second call fails here rather than refunding Stripe twice.
        if (invoice.Status != InvoiceStatus.Paid)
            return Result.Failure<InvoiceDto>(
                "Only a paid invoice can be refunded.",
                "VALIDATION_FAILED"
            );
        if (string.IsNullOrWhiteSpace(invoice.StripeInvoiceId))
            return Result.Failure<InvoiceDto>(
                "This invoice has no Stripe payment to refund.",
                "VALIDATION_FAILED"
            );

        Result refunded = await stripe.RefundInvoiceAsync(invoice.StripeInvoiceId, ct);
        if (refunded.IsFailure)
            return refunded.WithValue<InvoiceDto>(null!);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        int amountRefundedCents = invoice.AmountPaidCents;
        invoice.Status = InvoiceStatus.Refunded;
        invoice.AmountRefundedCents = amountRefundedCents;
        invoice.RefundedAt = now;

        db.IamAuditLogs.Add(
            new()
            {
                PrincipalId = actorAdminId ?? Guid.Empty,
                PrincipalType = IamPrincipalType.Employee,
                Permission = "invoice:refund",
                TargetBroadcasterId = invoice.BroadcasterId,
                TargetResource = invoice.Id.ToString(),
                Justification =
                    $"actor={actorAdminId?.ToString() ?? "system"};amount_refunded_cents={amountRefundedCents};currency={invoice.Currency}",
                BreakGlass = false,
                Outcome = IamOutcome.Allowed,
                OccurredAt = now,
                AffectedTenantCount = 1,
            }
        );

        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new InvoiceRefundedEvent
            {
                BroadcasterId = invoice.BroadcasterId,
                InvoiceId = invoice.Id,
                AmountRefundedCents = amountRefundedCents,
                Currency = invoice.Currency,
            },
            ct
        );
        return Result.Success(ToInvoiceDto(invoice));
    }

    private async Task<Subscription?> FindAsync(Guid broadcasterId, CancellationToken ct)
    {
        Subscription? sub = await db.Subscriptions.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId && s.DeletedAt == null,
            ct
        );
        // No message from Stripe ends a local plan, so it is closed here on its own end date.
        if (
            sub is { CancelAtPeriodEnd: true, CurrentPeriodEnd: { } end }
            && sub.IsLocal()
            && end <= clock.GetUtcNow().UtcDateTime
        )
        {
            sub.End(end);
            await db.SaveChangesAsync(ct);
        }
        return sub;
    }

    private async Task SyncChannelTierAsync(
        Guid broadcasterId,
        string tierKey,
        CancellationToken ct
    )
    {
        Domain.Identity.Entities.Channel? channel = await db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterId,
            ct
        );
        if (channel is not null)
            channel.BillingTierKey = tierKey;
    }

    private async Task<SubscriptionDto> ToDtoAsync(
        Guid broadcasterId,
        Subscription? sub,
        CancellationToken ct
    )
    {
        if (sub is not null)
        {
            BillingTier? tier = await db.BillingTiers.FirstOrDefaultAsync(
                t => t.Id == sub.TierId,
                ct
            );
            SubscriptionDto billed = new(
                sub.Id,
                broadcasterId,
                tier?.Key ?? "",
                tier?.DisplayName ?? "",
                StatusString(sub.Status),
                sub.CancelAtPeriodEnd,
                ToOffset(sub.CurrentPeriodEnd),
                ToOffset(sub.TrialEndsAt),
                ToOffset(sub.GracePeriodEndsAt),
                sub.IsInviteOnlyGrant,
                tier?.AllowsCustomBotName ?? false,
                tier?.PrioritySupport ?? false,
                IsGift: false,
                GiftEndsAt: null
            );
            return await WithGiftAsync(billed, sub, ct);
        }

        // Synthesized view from the resolved entitlement (free / self-host / unsubscribed base).
        EntitlementDto entitlement = (await tiers.GetEntitlementAsync(broadcasterId, ct)).Value;
        BillingTier? entTier = await db.BillingTiers.FirstOrDefaultAsync(
            t => t.Key == entitlement.TierKey,
            ct
        );
        SubscriptionDto unsubscribed = new(
            Guid.Empty,
            broadcasterId,
            entitlement.TierKey,
            entTier?.DisplayName ?? entitlement.TierKey,
            "active",
            false,
            null,
            null,
            null,
            false,
            entitlement.AllowsCustomBotName,
            entitlement.PrioritySupport,
            IsGift: false,
            GiftEndsAt: null
        );
        return await WithGiftAsync(unsubscribed, sub: null, ct);
    }

    // A live gift that lifts the channel above what it pays for: the plan shown is the one the entitlement
    // resolved to. With no running paid plan under it, nothing is billed, so it reads as an unbilled grant.
    private async Task<SubscriptionDto> WithGiftAsync(
        SubscriptionDto billed,
        Subscription? sub,
        CancellationToken ct
    )
    {
        Result<EntitlementDto> resolved = await tiers.GetEntitlementAsync(billed.BroadcasterId, ct);
        if (resolved.IsFailure)
            return billed;

        BillingTier? tier = await db.BillingTiers.FirstOrDefaultAsync(
            t => t.Key == resolved.Value.TierKey,
            ct
        );
        if (tier is null)
            return billed;

        DateTime now = clock.GetUtcNow().UtcDateTime;
        bool runsOnThisTier =
            sub is not null
            && await db
                .Subscriptions.WhereLive(now)
                .AnyAsync(s => s.Id == sub.Id && s.TierId == tier.Id, ct);
        if (runsOnThisTier)
            return billed;

        List<EntitlementGrant> gifts = await db
            .EntitlementGrants.WhereLive(now)
            .Where(g => g.BroadcasterId == billed.BroadcasterId && g.GrantedTierId == tier.Id)
            .ToListAsync(ct);
        if (gifts.Count == 0)
            return billed;

        SubscriptionDto gifted = billed with
        {
            TierKey = tier.Key,
            TierDisplayName = tier.DisplayName,
            AllowsCustomBotName = resolved.Value.AllowsCustomBotName,
            PrioritySupport = resolved.Value.PrioritySupport,
            IsGift = true,
            GiftEndsAt = gifts.Any(g => g.ExpiresAt is null) switch
            {
                true => null,
                false => ToOffset(gifts.Max(g => g.ExpiresAt)),
            },
        };
        bool ended =
            sub is null
            || sub.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Incomplete;
        if (!ended)
            return gifted;

        return gifted with
        {
            Status = "active",
            CancelAtPeriodEnd = false,
            CurrentPeriodEnd = null,
            TrialEndsAt = null,
            GracePeriodEndsAt = null,
            IsInviteOnlyGrant = true,
        };
    }

    private InvoiceDto ToInvoiceDto(Invoice i) =>
        new(
            i.Id,
            i.Number,
            StringForInvoice(i.Status),
            i.AmountDueCents,
            i.AmountPaidCents,
            i.Currency,
            ToOffset(i.PeriodStart),
            ToOffset(i.PeriodEnd),
            new(i.IssuedAt, TimeSpan.Zero),
            ToOffset(i.PaidAt),
            i.HostedInvoiceUrl,
            ToOffset(i.DueAt),
            i.ResolveDunningStatus(clock.GetUtcNow()).ToString(),
            i.AmountRefundedCents,
            ToOffset(i.RefundedAt)
        );

    private static DateTimeOffset? ToOffset(DateTime? value) =>
        value is { } d ? new DateTimeOffset(d, TimeSpan.Zero) : null;

    private static string StatusString(SubscriptionStatus status) =>
        status switch
        {
            SubscriptionStatus.Active => "active",
            SubscriptionStatus.Trialing => "trialing",
            SubscriptionStatus.PastDue => "past_due",
            SubscriptionStatus.Canceled => "canceled",
            _ => "incomplete",
        };

    private static InvoiceStatus ParseInvoiceStatus(string status) =>
        status.ToLowerInvariant() switch
        {
            "open" => InvoiceStatus.Open,
            "paid" => InvoiceStatus.Paid,
            "void" => InvoiceStatus.Void,
            "uncollectible" => InvoiceStatus.Uncollectible,
            _ => InvoiceStatus.Draft,
        };

    private static string StringForInvoice(InvoiceStatus status) =>
        status switch
        {
            InvoiceStatus.Open => "open",
            InvoiceStatus.Paid => "paid",
            InvoiceStatus.Void => "void",
            InvoiceStatus.Uncollectible => "uncollectible",
            InvoiceStatus.Refunded => "refunded",
            _ => "draft",
        };
}
