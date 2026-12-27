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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Billing.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>
/// Proves the subscription lifecycle core (monetization-billing.md §3.1): an invite/admin grant assigns the tier,
/// syncs <c>Channels.BillingTierKey</c>, and fires the tier-changed event; an unsubscribed read synthesizes the
/// entitlement view; cancel-at-period-end + resume toggle the flag; an inbound Stripe subscription event
/// converges the status; and the outbound Stripe operations are unavailable until the gateway lands.
/// </summary>
public sealed class SubscriptionServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e7");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static (SubscriptionService Sut, AuthDbContext Db, RecordingEventBus Bus) Build(
        IStripeGateway? stripe = null
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        RecordingEventBus bus = new();
        IConfiguration config = Substitute.For<IConfiguration>();
        config["App:BaseUrl"].Returns("https://bot.example");
        SubscriptionService sut = new(
            db,
            new BillingTierService(db, TimeProvider.System, TestTiers.Unsubscribed()),
            stripe ?? Substitute.For<IStripeGateway>(),
            config,
            bus,
            new FakeTimeProvider(Now)
        );
        return (sut, db, bus);
    }

    private static async Task SeedAsync(
        AuthDbContext db,
        string mode = AuthEnums.DeploymentMode.Saas
    )
    {
        await new BillingTierSeeder(db).SeedAsync();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                TwitchChannelId = "t1",
                Name = "chan",
                NameNormalized = "chan",
                DeploymentMode = mode,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GrantTier_assigns_the_tier_and_syncs_the_channel()
    {
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");

        Guid actor = Guid.CreateVersion7();

        Result<SubscriptionDto> result = await sut.GrantTierAsync(
            Channel,
            pro.Id,
            isInviteOnlyGrant: true,
            actor
        );

        IamAuditLog audit = await db.IamAuditLogs.SingleAsync();
        audit.Permission.Should().Be("billing_tier:grant");
        audit.PrincipalId.Should().Be(actor);
        audit.TargetBroadcasterId.Should().Be(Channel);
        audit.TargetResource.Should().Be("pro");
        result.Value.TierKey.Should().Be("pro");
        result.Value.IsInviteOnlyGrant.Should().BeTrue();
        db.Channels.Single(c => c.Id == Channel).BillingTierKey.Should().Be("pro");
        db.Subscriptions.Single(s => s.BroadcasterId == Channel).TierId.Should().Be(pro.Id);
        bus.Published.OfType<SubscriptionTierChangedEvent>()
            .Should()
            .ContainSingle(e => e.ToTierKey == "pro" && e.IsInviteOnlyGrant);
    }

    [Fact]
    public async Task A_granted_tier_reaches_every_channel_of_the_owner_but_not_one_that_pays_itself()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(tier => tier.Key == "pro");
        BillingTier baseTier = await db.BillingTiers.FirstAsync(tier => tier.Key == "base");
        Guid owner = Guid.CreateVersion7();
        (await db.Channels.SingleAsync()).OwnerUserId = owner;
        Guid youTube = Guid.CreateVersion7();
        Guid paying = Guid.CreateVersion7();
        Guid stranger = Guid.CreateVersion7();
        foreach (Guid other in new[] { youTube, paying, stranger })
            db.Channels.Add(
                new()
                {
                    Id = other,
                    OwnerUserId = other == stranger ? Guid.CreateVersion7() : owner,
                    ExternalChannelId = other.ToString(),
                    Name = "chan",
                    NameNormalized = "chan",
                    BillingTierKey = "base",
                }
            );
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = paying,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
                StripeSubscriptionId = "sub_own",
            }
        );
        await db.SaveChangesAsync();

        await sut.GrantTierAsync(Channel, pro.Id, isInviteOnlyGrant: true, actorUserId: null);

        Dictionary<Guid, string> tiers = await db.Channels.ToDictionaryAsync(
            channel => channel.Id,
            channel => channel.BillingTierKey
        );
        tiers[Channel].Should().Be("pro");
        tiers[youTube].Should().Be("pro");
        tiers[paying].Should().Be("base");
        tiers[stranger].Should().Be("base");
        (await db.Subscriptions.SingleAsync(plan => plan.BroadcasterId == youTube))
            .TierId.Should()
            .Be(pro.Id);
        (await db.Subscriptions.SingleAsync(plan => plan.BroadcasterId == paying))
            .TierId.Should()
            .Be(baseTier.Id);
    }

    [Fact]
    public async Task GetSubscription_synthesizes_the_entitlement_view_for_self_host()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db, AuthEnums.DeploymentMode.SelfHostFull);

        Result<SubscriptionDto> result = await sut.GetSubscriptionAsync(Channel);

        result.Value.TierKey.Should().Be("free");
        result.Value.AllowsCustomBotName.Should().BeTrue();
    }

    [Fact]
    public async Task Cancel_keeps_the_reason_the_streamer_gave_on_the_journaled_event()
    {
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        await sut.GrantTierAsync(Channel, pro.Id, isInviteOnlyGrant: false, actorUserId: null);

        await sut.CancelAsync(Channel, new(AtPeriodEnd: true, "  too pricey "));

        bus.Published.OfType<SubscriptionCanceledEvent>()
            .Should()
            .ContainSingle(e => e.Reason == "too pricey");
    }

    [Fact]
    public async Task GetSubscription_shows_the_tier_a_live_gift_grants()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        db.EntitlementGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                GrantedTierId = pro.Id,
                Reason = "test gift",
                IssuedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        Result<SubscriptionDto> result = await sut.GetSubscriptionAsync(Channel);

        result.Value.TierKey.Should().Be("pro");
        result.Value.IsGift.Should().BeTrue();
        result.Value.GiftEndsAt.Should().BeNull();
    }

    [Fact]
    public async Task Cancel_at_period_end_then_resume_toggles_the_flag()
    {
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        await sut.GrantTierAsync(Channel, pro.Id, isInviteOnlyGrant: false, actorUserId: null);

        Result<SubscriptionDto> canceled = await sut.CancelAsync(
            Channel,
            new(AtPeriodEnd: true, null)
        );
        canceled.Value.CancelAtPeriodEnd.Should().BeTrue();
        bus.Published.OfType<SubscriptionCanceledEvent>()
            .Should()
            .ContainSingle(e => e.AtPeriodEnd);

        Result<SubscriptionDto> resumed = await sut.ResumeAsync(Channel);
        resumed.Value.CancelAtPeriodEnd.Should().BeFalse();
        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.BroadcasterId == Channel && e.Domain == "billing" && e.Action == "updated"
            );
    }

    [Fact]
    public async Task Apply_stripe_subscription_event_converges_the_status()
    {
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = pro.Id,
                Status = SubscriptionStatus.Incomplete,
                StripeSubscriptionId = "sub_123",
            }
        );
        await db.SaveChangesAsync();

        Result result = await sut.ApplyStripeSubscriptionEventAsync(
            new(
                "evt_1",
                "customer.subscription.updated",
                "cus_1",
                "sub_123",
                null,
                "active",
                Now.AddDays(-1),
                Now.AddDays(29),
                null,
                false
            )
        );

        result.IsSuccess.Should().BeTrue();
        db.Subscriptions.Single().Status.Should().Be(SubscriptionStatus.Active);
        bus.Published.OfType<SubscriptionStatusChangedEvent>()
            .Should()
            .ContainSingle(e => e.FromStatus == "incomplete" && e.ToStatus == "active");
    }

    [Fact]
    public async Task A_renewal_reaches_the_channel_that_shares_the_plan_and_gives_none_to_a_channel_without_one()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);
        Subscription paid = await SeedStripeSubscriptionAsync(db);
        Guid owner = Guid.CreateVersion7();
        (await db.Channels.SingleAsync()).OwnerUserId = owner;
        Guid sharing = Guid.CreateVersion7();
        Guid withoutPlan = Guid.CreateVersion7();
        foreach (Guid other in new[] { sharing, withoutPlan })
            db.Channels.Add(
                new()
                {
                    Id = other,
                    OwnerUserId = owner,
                    ExternalChannelId = other.ToString(),
                    Name = "chan",
                    NameNormalized = "chan",
                }
            );
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = sharing,
                TierId = paid.TierId,
                Status = paid.Status,
            }
        );
        await db.SaveChangesAsync();

        Result result = await sut.ApplyStripeSubscriptionEventAsync(
            new(
                "evt_renewal",
                "customer.subscription.updated",
                "cus_1",
                "sub_live_1",
                null,
                "active",
                Now,
                Now.AddDays(30),
                null,
                false
            )
        );

        result.IsSuccess.Should().BeTrue();
        Dictionary<Guid, DateTime?> periodEnds = await db.Subscriptions.ToDictionaryAsync(
            plan => plan.BroadcasterId,
            plan => plan.CurrentPeriodEnd
        );
        DateTime renewedUntil = Now.AddDays(30).UtcDateTime;
        periodEnds
            .Should()
            .BeEquivalentTo(
                new Dictionary<Guid, DateTime?>
                {
                    [Channel] = renewedUntil,
                    [sharing] = renewedUntil,
                }
            );
    }

    // ─── Self-serve tier change (§3.1 ChangeTierAsync — no longer a stub) ───

    private static async Task<Subscription> SeedStripeSubscriptionAsync(
        AuthDbContext db,
        string tierKey = "base",
        string stripeId = "sub_live_1"
    )
    {
        BillingTier tier = await db.BillingTiers.FirstAsync(t => t.Key == tierKey);
        Subscription sub = new()
        {
            BroadcasterId = Channel,
            TierId = tier.Id,
            Status = SubscriptionStatus.Active,
            StripeSubscriptionId = stripeId,
        };
        db.Subscriptions.Add(sub);
        await db.SaveChangesAsync();
        return sub;
    }

    private static async Task MakePurchasableAsync(AuthDbContext db, string tierKey, string priceId)
    {
        BillingTier tier = await db.BillingTiers.FirstAsync(t => t.Key == tierKey);
        tier.StripePriceId = priceId;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ChangeTier_reprices_stripe_switches_locally_and_publishes()
    {
        IStripeGateway stripe = Substitute.For<IStripeGateway>();
        stripe
            .ChangeSubscriptionPriceAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build(stripe);
        await SeedAsync(db);
        await MakePurchasableAsync(db, "pro", "price_pro");
        Subscription sub = await SeedStripeSubscriptionAsync(db, tierKey: "base");

        Result<SubscriptionDto> result = await sut.ChangeTierAsync(
            Channel,
            new("pro", AtPeriodEnd: false)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // Stripe was repriced FIRST, with immediate proration (AtPeriodEnd=false).
        await stripe
            .Received(1)
            .ChangeSubscriptionPriceAsync(
                "sub_live_1",
                "price_pro",
                true,
                Arg.Any<CancellationToken>()
            );
        // The local subscription and the channel's tier mirror both switched.
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        (await db.Subscriptions.SingleAsync(s => s.Id == sub.Id)).TierId.Should().Be(pro.Id);
        (await db.Channels.SingleAsync(c => c.Id == Channel)).BillingTierKey.Should().Be("pro");
        SubscriptionTierChangedEvent published = bus
            .Published.OfType<SubscriptionTierChangedEvent>()
            .Single();
        published.FromTierKey.Should().Be("base");
        published.ToTierKey.Should().Be("pro");
    }

    [Fact]
    public async Task ChangeTier_at_period_end_switches_without_proration()
    {
        IStripeGateway stripe = Substitute.For<IStripeGateway>();
        stripe
            .ChangeSubscriptionPriceAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        (SubscriptionService sut, AuthDbContext db, _) = Build(stripe);
        await SeedAsync(db);
        await MakePurchasableAsync(db, "pro", "price_pro");
        await SeedStripeSubscriptionAsync(db, tierKey: "base");

        await sut.ChangeTierAsync(Channel, new("pro", AtPeriodEnd: true));

        await stripe
            .Received(1)
            .ChangeSubscriptionPriceAsync(
                "sub_live_1",
                "price_pro",
                false,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChangeTier_without_a_stripe_backed_subscription_is_refused()
    {
        IStripeGateway stripe = Substitute.For<IStripeGateway>();
        (SubscriptionService sut, AuthDbContext db, _) = Build(stripe);
        await SeedAsync(db);
        await MakePurchasableAsync(db, "pro", "price_pro");
        // A grant-style subscription: local row, no Stripe id — nothing to reprice.
        BillingTier baseTier = await db.BillingTiers.FirstAsync(t => t.Key == "base");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
            }
        );
        await db.SaveChangesAsync();

        Result<SubscriptionDto> result = await sut.ChangeTierAsync(
            Channel,
            new("pro", AtPeriodEnd: false)
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await stripe
            .DidNotReceive()
            .ChangeSubscriptionPriceAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChangeTier_gateway_failure_leaves_local_state_untouched()
    {
        IStripeGateway stripe = Substitute.For<IStripeGateway>();
        stripe
            .ChangeSubscriptionPriceAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("Stripe down", "SERVICE_UNAVAILABLE"));
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build(stripe);
        await SeedAsync(db);
        await MakePurchasableAsync(db, "pro", "price_pro");
        Subscription sub = await SeedStripeSubscriptionAsync(db, tierKey: "base");
        Guid tierBefore = sub.TierId;

        Result<SubscriptionDto> result = await sut.ChangeTierAsync(
            Channel,
            new("pro", AtPeriodEnd: false)
        );

        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        (await db.Subscriptions.SingleAsync(s => s.Id == sub.Id)).TierId.Should().Be(tierBefore);
        bus.Published.OfType<SubscriptionTierChangedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeTier_to_the_current_tier_is_a_noop_without_a_stripe_call()
    {
        IStripeGateway stripe = Substitute.For<IStripeGateway>();
        (SubscriptionService sut, AuthDbContext db, _) = Build(stripe);
        await SeedAsync(db);
        await MakePurchasableAsync(db, "base", "price_base");
        await SeedStripeSubscriptionAsync(db, tierKey: "base");

        Result<SubscriptionDto> result = await sut.ChangeTierAsync(
            Channel,
            new("base", AtPeriodEnd: false)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await stripe
            .DidNotReceive()
            .ChangeSubscriptionPriceAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChangeTier_to_a_non_purchasable_tier_is_refused()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db); // seeded tiers carry no Stripe price id by default
        await SeedStripeSubscriptionAsync(db, tierKey: "base");

        (await sut.ChangeTierAsync(Channel, new("pro", false)))
            .ErrorCode.Should()
            .Be("VALIDATION_FAILED");
        (await sut.ChangeTierAsync(Channel, new("nope", false))).ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task StartCheckout_for_a_tier_without_a_stripe_price_is_validation_failed()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db); // seeded tiers carry no Stripe price id by default

        Result<CheckoutSessionDto> result = await sut.StartCheckoutAsync(
            Channel,
            new("pro", null, null)
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task StartCheckout_for_a_purchasable_tier_opens_a_gateway_checkout()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway
            .CreateCheckoutSessionAsync(
                "price_pro",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new CheckoutSessionDto("https://checkout.stripe/abc", "cs_1")));
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        pro.StripePriceId = "price_pro";
        await db.SaveChangesAsync();

        Result<CheckoutSessionDto> result = await sut.StartCheckoutAsync(
            Channel,
            new("pro", null, null)
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.CheckoutUrl.Should().Be("https://checkout.stripe/abc");
        await gateway
            .Received()
            .CreateCheckoutSessionAsync(
                "price_pro",
                Channel.ToString(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task StartCheckout_with_a_forwarded_tunnel_origin_builds_return_urls_from_it()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway
            .CreateCheckoutSessionAsync(
                "price_pro",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new CheckoutSessionDto("https://checkout.stripe/abc", "cs_1")));
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        pro.StripePriceId = "price_pro";
        await db.SaveChangesAsync();

        // Config carries the loopback-ish App:BaseUrl ("https://bot.example" per Build()) — the forwarded
        // tunnel origin passed in explicitly must win over it, matching PublicOriginExtensions precedence.
        await sut.StartCheckoutAsync(
            Channel,
            new("pro", null, null),
            publicOrigin: "https://bot-dev.nomercy.tv"
        );

        await gateway
            .Received()
            .CreateCheckoutSessionAsync(
                "price_pro",
                Channel.ToString(),
                "https://bot-dev.nomercy.tv/billing/success",
                "https://bot-dev.nomercy.tv/billing/cancel",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task StartCheckout_with_no_forwarded_origin_falls_back_to_the_configured_base_url()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway
            .CreateCheckoutSessionAsync(
                "price_pro",
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new CheckoutSessionDto("https://checkout.stripe/abc", "cs_1")));
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        pro.StripePriceId = "price_pro";
        await db.SaveChangesAsync();

        // No publicOrigin supplied — behaviour is unchanged: falls back to the configured App:BaseUrl
        // ("https://bot.example" per Build()).
        await sut.StartCheckoutAsync(Channel, new("pro", null, null));

        await gateway
            .Received()
            .CreateCheckoutSessionAsync(
                "price_pro",
                Channel.ToString(),
                "https://bot.example/billing/success",
                "https://bot.example/billing/cancel",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task BillingPortal_with_a_forwarded_tunnel_origin_builds_the_return_url_from_it()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway
            .CreateBillingPortalSessionAsync(
                "sub_live_1",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new BillingPortalDto("https://billing.stripe/portal/xyz")));
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        await SeedStripeSubscriptionAsync(db, tierKey: "pro");

        await sut.CreateBillingPortalSessionAsync(
            Channel,
            publicOrigin: "https://bot-dev.nomercy.tv"
        );

        await gateway
            .Received()
            .CreateBillingPortalSessionAsync(
                "sub_live_1",
                "https://bot-dev.nomercy.tv/billing",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task BillingPortal_with_no_forwarded_origin_falls_back_to_the_configured_base_url()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway
            .CreateBillingPortalSessionAsync(
                "sub_live_1",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new BillingPortalDto("https://billing.stripe/portal/xyz")));
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        await SeedStripeSubscriptionAsync(db, tierKey: "pro");

        await sut.CreateBillingPortalSessionAsync(Channel);

        await gateway
            .Received()
            .CreateBillingPortalSessionAsync(
                "sub_live_1",
                "https://bot.example/billing",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task BillingPortal_without_a_stripe_subscription_is_not_found()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);

        Result<BillingPortalDto> result = await sut.CreateBillingPortalSessionAsync(Channel);

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    // ── RefundInvoiceAsync (platform-admin billing:refund, S086e) ──────────────────────────────

    private static async Task<Invoice> SeedPaidInvoiceAsync(AuthDbContext db)
    {
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        Subscription sub = new()
        {
            BroadcasterId = Channel,
            TierId = pro.Id,
            Status = SubscriptionStatus.Active,
            StripeSubscriptionId = "sub_1",
        };
        db.Subscriptions.Add(sub);
        Invoice invoice = new()
        {
            BroadcasterId = Channel,
            SubscriptionId = sub.Id,
            StripeInvoiceId = "in_1",
            Status = InvoiceStatus.Paid,
            AmountDueCents = 1_999,
            AmountPaidCents = 1_999,
            Currency = "usd",
            IssuedAt = Now.UtcDateTime,
            PaidAt = Now.UtcDateTime,
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    [Fact]
    public async Task RefundInvoiceAsync_refunds_via_stripe_marks_the_invoice_refunded_and_publishes_the_event()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway.RefundInvoiceAsync("in_1", Arg.Any<CancellationToken>()).Returns(Result.Success());
        (SubscriptionService sut, AuthDbContext db, RecordingEventBus bus) = Build(gateway);
        await SeedAsync(db);
        Invoice invoice = await SeedPaidInvoiceAsync(db);

        Result<InvoiceDto> result = await sut.RefundInvoiceAsync(invoice.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("refunded");
        (await db.Invoices.FirstAsync(i => i.Id == invoice.Id))
            .Status.Should()
            .Be(InvoiceStatus.Refunded);
        await gateway.Received(1).RefundInvoiceAsync("in_1", Arg.Any<CancellationToken>());
        bus.Published.OfType<InvoiceRefundedEvent>()
            .Should()
            .ContainSingle(e =>
                e.InvoiceId == invoice.Id
                && e.AmountRefundedCents == 1_999
                && e.Currency == "usd"
                && e.BroadcasterId == Channel
            );
    }

    [Fact]
    public async Task RefundInvoiceAsync_on_an_unpaid_invoice_is_rejected_and_stripe_is_never_called()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        Invoice invoice = await SeedPaidInvoiceAsync(db);
        invoice.Status = InvoiceStatus.Open;
        await db.SaveChangesAsync();

        Result<InvoiceDto> result = await sut.RefundInvoiceAsync(invoice.Id);

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        await gateway.DidNotReceiveWithAnyArgs().RefundInvoiceAsync(default!);
    }

    [Fact]
    public async Task RefundInvoiceAsync_on_an_unknown_invoice_is_not_found()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);

        Result<InvoiceDto> result = await sut.RefundInvoiceAsync(Guid.NewGuid());

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task RefundInvoiceAsync_records_the_refunded_amount_and_writes_an_audit_entry()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway.RefundInvoiceAsync("in_1", Arg.Any<CancellationToken>()).Returns(Result.Success());
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        Invoice invoice = await SeedPaidInvoiceAsync(db);
        Guid admin = Guid.Parse("0192a000-0000-7000-8000-0000000000ad");

        Result<InvoiceDto> result = await sut.RefundInvoiceAsync(invoice.Id, admin);

        result.IsSuccess.Should().BeTrue();
        result.Value.AmountRefundedCents.Should().Be(1_999);
        result.Value.RefundedAt.Should().Be(Now);

        Invoice persisted = await db.Invoices.FirstAsync(i => i.Id == invoice.Id);
        persisted.AmountRefundedCents.Should().Be(1_999);
        persisted.RefundedAt.Should().Be(Now.UtcDateTime);

        IamAuditLog audit = await db.IamAuditLogs.SingleAsync(l =>
            l.Permission == "invoice:refund"
        );
        audit.PrincipalId.Should().Be(admin);
        audit.TargetBroadcasterId.Should().Be(Channel);
        audit.TargetResource.Should().Be(invoice.Id.ToString());
        audit.Justification.Should().Contain("amount_refunded_cents=1999");
        audit.Outcome.Should().Be(IamOutcome.Allowed);
    }

    [Fact]
    public async Task RefundInvoiceAsync_a_second_time_on_the_same_invoice_is_rejected_not_double_refunded()
    {
        IStripeGateway gateway = Substitute.For<IStripeGateway>();
        gateway.RefundInvoiceAsync("in_1", Arg.Any<CancellationToken>()).Returns(Result.Success());
        (SubscriptionService sut, AuthDbContext db, _) = Build(gateway);
        await SeedAsync(db);
        Invoice invoice = await SeedPaidInvoiceAsync(db);

        Result<InvoiceDto> first = await sut.RefundInvoiceAsync(invoice.Id);
        first.IsSuccess.Should().BeTrue();

        Result<InvoiceDto> second = await sut.RefundInvoiceAsync(invoice.Id);

        second.IsFailure.Should().BeTrue();
        second.ErrorCode.Should().Be("VALIDATION_FAILED");
        // Stripe was only ever asked to refund once — the second call never re-hits the gateway.
        await gateway.Received(1).RefundInvoiceAsync("in_1", Arg.Any<CancellationToken>());
        (await db.Invoices.FirstAsync(i => i.Id == invoice.Id))
            .AmountRefundedCents.Should()
            .Be(1_999);
    }

    // ── ListInvoicesForAdminAsync (platform-admin billing:read, S-ADMIN-4c) ────────────────────

    [Fact]
    public async Task ListInvoicesForAdminAsync_returns_the_real_shape_newest_first()
    {
        (SubscriptionService sut, AuthDbContext db, _) = Build();
        await SeedAsync(db);
        BillingTier pro = await db.BillingTiers.FirstAsync(t => t.Key == "pro");
        Subscription sub = new()
        {
            BroadcasterId = Channel,
            TierId = pro.Id,
            Status = SubscriptionStatus.Active,
        };
        db.Subscriptions.Add(sub);
        Invoice older = new()
        {
            BroadcasterId = Channel,
            SubscriptionId = sub.Id,
            StripeInvoiceId = "in_old",
            Number = "INV-001",
            Status = InvoiceStatus.Paid,
            AmountDueCents = 500,
            AmountPaidCents = 500,
            Currency = "usd",
            IssuedAt = Now.UtcDateTime.AddDays(-30),
            PaidAt = Now.UtcDateTime.AddDays(-30),
        };
        Invoice newer = new()
        {
            BroadcasterId = Channel,
            SubscriptionId = sub.Id,
            StripeInvoiceId = "in_new",
            Number = "INV-002",
            Status = InvoiceStatus.Open,
            AmountDueCents = 1_500,
            AmountPaidCents = 0,
            Currency = "usd",
            IssuedAt = Now.UtcDateTime,
            DueAt = Now.UtcDateTime.AddDays(-1), // already past due
        };
        db.Invoices.AddRange(older, newer);
        await db.SaveChangesAsync();

        Result<IReadOnlyList<InvoiceDto>> result = await sut.ListInvoicesForAdminAsync(Channel);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Id.Should().Be(newer.Id); // newest first
        result.Value[0].Number.Should().Be("INV-002");
        result.Value[0].Status.Should().Be("open");
        result.Value[0].AmountDueCents.Should().Be(1_500);
        result.Value[0].Currency.Should().Be("usd");
        result.Value[0].DunningStatus.Should().Be(nameof(InvoiceDunningStatus.PastDue));
        result.Value[1].Id.Should().Be(older.Id);
        result.Value[1].Status.Should().Be("paid");
        result.Value[1].AmountPaidCents.Should().Be(500);
        result.Value[1].DunningStatus.Should().Be(nameof(InvoiceDunningStatus.NotDunning));
        result.Value[1].PaidAt.Should().Be(Now.AddDays(-30));
    }

    [Fact]
    public async Task ListInvoicesForAdminAsync_on_an_unknown_channel_is_not_found()
    {
        (SubscriptionService sut, _, _) = Build();

        Result<IReadOnlyList<InvoiceDto>> result = await sut.ListInvoicesForAdminAsync(
            Guid.NewGuid()
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    // ── Invoice.ResolveDunningStatus — real data the system reads (S-ADMIN-4c) ─────────────────

    [Fact]
    public void ResolveDunningStatus_an_open_invoice_past_its_due_date_is_past_due()
    {
        Invoice invoice = new()
        {
            Status = InvoiceStatus.Open,
            Currency = "usd",
            DueAt = Now.UtcDateTime.AddDays(-1),
        };

        invoice.ResolveDunningStatus(Now).Should().Be(InvoiceDunningStatus.PastDue);
    }

    [Fact]
    public void ResolveDunningStatus_an_open_invoice_not_yet_due_is_current()
    {
        Invoice invoice = new()
        {
            Status = InvoiceStatus.Open,
            Currency = "usd",
            DueAt = Now.UtcDateTime.AddDays(5),
        };

        invoice.ResolveDunningStatus(Now).Should().Be(InvoiceDunningStatus.Current);
    }

    [Fact]
    public void ResolveDunningStatus_a_paid_invoice_past_its_old_due_date_is_never_past_due()
    {
        Invoice invoice = new()
        {
            Status = InvoiceStatus.Paid,
            Currency = "usd",
            DueAt = Now.UtcDateTime.AddYears(-1),
        };

        invoice.ResolveDunningStatus(Now).Should().Be(InvoiceDunningStatus.NotDunning);
    }
}
