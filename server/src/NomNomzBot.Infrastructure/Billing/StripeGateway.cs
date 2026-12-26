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

using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using Stripe;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// The outbound Stripe boundary (monetization-billing.md §3.1) over Stripe.net. Configured from
/// <c>Stripe:SecretKey</c>; with no key (self-host / unconfigured SaaS) every call fails closed with
/// <c>SERVICE_UNAVAILABLE</c> so nothing 500s. Redirects/PII are Stripe-hosted — we never see card data — and the
/// already-wired inbound webhook converges the local subscription after checkout completes.
/// </summary>
public sealed class StripeGateway : IStripeGateway
{
    // A person waits for the answer, so a silent Stripe is given up on after two tries of ten seconds.
    internal static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(10);
    private const int Retries = 1;

    private readonly IStripeClient? _client;

    public StripeGateway(IConfiguration configuration, HttpClient http)
    {
        string? secretKey = configuration["Stripe:SecretKey"];
        if (!string.IsNullOrWhiteSpace(secretKey))
            _client = new StripeClient(
                secretKey,
                httpClient: new SystemNetHttpClient(http, Retries)
            );
    }

    public Task<Result<StripePlanStateDto>> SetCancelAtPeriodEndAsync(
        string stripeSubscriptionId,
        bool cancel,
        CancellationToken cancellationToken = default
    ) =>
        ChangeEndAsync(
            stripeSubscriptionId,
            current => current.CancelAtPeriodEnd == cancel,
            subscriptions =>
                subscriptions.UpdateAsync(
                    stripeSubscriptionId,
                    new() { CancelAtPeriodEnd = cancel },
                    NewWrite(),
                    cancellationToken
                ),
            cancellationToken
        );

    public Task<Result<StripePlanStateDto>> CancelNowAsync(
        string stripeSubscriptionId,
        CancellationToken cancellationToken = default
    ) =>
        ChangeEndAsync(
            stripeSubscriptionId,
            HasEnded,
            subscriptions =>
                subscriptions.CancelAsync(
                    stripeSubscriptionId,
                    new(),
                    NewWrite(),
                    cancellationToken
                ),
            cancellationToken
        );

    // Stripe refuses a write on a subscription that is over, so the state is read first. A subscription that
    // Stripe cannot find is a failure, not an end: the key can be of another account.
    private async Task<Result<StripePlanStateDto>> ChangeEndAsync(
        string stripeSubscriptionId,
        Func<Subscription, bool> isDone,
        Func<Stripe.SubscriptionService, Task<Subscription>> write,
        CancellationToken ct
    )
    {
        if (_client is null)
            return Result.Failure<StripePlanStateDto>(
                "Stripe billing is not configured, so the plan did not change.",
                "SERVICE_UNAVAILABLE"
            );

        try
        {
            Stripe.SubscriptionService subscriptions = new(_client);
            Subscription plan = await subscriptions.GetAsync(
                stripeSubscriptionId,
                cancellationToken: ct
            );
            if (!HasEnded(plan) && !isDone(plan))
                plan = await write(subscriptions);
            return Result.Success(
                new StripePlanStateDto(HasEnded(plan), plan.CancelAtPeriodEnd, EndOf(plan))
            );
        }
        catch (StripeException ex)
        {
            return Result.Failure<StripePlanStateDto>(
                $"Stripe refused the change, so the plan did not change: {ex.Message}",
                "SERVICE_UNAVAILABLE"
            );
        }
        catch (Exception ex) when (IsNoAnswer(ex, ct))
        {
            return Result.Failure<StripePlanStateDto>(
                "Stripe did not answer, so the change is not confirmed. Try again in a few minutes.",
                "SERVICE_UNAVAILABLE"
            );
        }
    }

    private static bool HasEnded(Subscription plan) => StripePlanStatus.HasEnded(plan.Status);

    private static DateTimeOffset? EndOf(Subscription plan)
    {
        DateTime? end = plan.CancelAt ?? plan.Items?.Data?.FirstOrDefault()?.CurrentPeriodEnd;
        return end is { } utc ? new DateTimeOffset(utc, TimeSpan.Zero) : null;
    }

    // Stripe replays the first answer of a key for a day, so a fixed key would turn cancel, keep, cancel into
    // nothing. A key per write still protects the retry inside that write.
    private static RequestOptions NewWrite() =>
        new() { IdempotencyKey = Guid.NewGuid().ToString() };

    private static bool IsNoAnswer(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException
        || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    public async Task<Result<CheckoutSessionDto>> CreateCheckoutSessionAsync(
        string priceId,
        string clientReferenceId,
        string successUrl,
        string cancelUrl,
        CancellationToken cancellationToken = default
    )
    {
        if (_client is null)
            return Result.Failure<CheckoutSessionDto>(
                "Stripe billing is not configured.",
                "SERVICE_UNAVAILABLE"
            );

        try
        {
            Stripe.Checkout.SessionCreateOptions options = new()
            {
                Mode = "subscription",
                LineItems = [new() { Price = priceId, Quantity = 1 }],
                ClientReferenceId = clientReferenceId,
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
            };
            Stripe.Checkout.Session session = await new Stripe.Checkout.SessionService(
                _client
            ).CreateAsync(options, cancellationToken: cancellationToken);
            return Result.Success(new CheckoutSessionDto(session.Url, session.Id));
        }
        catch (StripeException ex)
        {
            return Result.Failure<CheckoutSessionDto>(
                $"Stripe checkout failed: {ex.Message}",
                "SERVICE_UNAVAILABLE"
            );
        }
    }

    public async Task<Result> ChangeSubscriptionPriceAsync(
        string stripeSubscriptionId,
        string newPriceId,
        bool prorate,
        CancellationToken cancellationToken = default
    )
    {
        if (_client is null)
            return Result.Failure("Stripe billing is not configured.", "SERVICE_UNAVAILABLE");

        try
        {
            Stripe.SubscriptionService subscriptions = new(_client);
            Subscription current = await subscriptions.GetAsync(
                stripeSubscriptionId,
                cancellationToken: cancellationToken
            );
            string? itemId = current.Items?.Data?.FirstOrDefault()?.Id;
            if (itemId is null)
                return Result.Failure(
                    "The Stripe subscription carries no items to switch.",
                    "VALIDATION_FAILED"
                );

            SubscriptionUpdateOptions options = new()
            {
                Items = [new() { Id = itemId, Price = newPriceId }],
                ProrationBehavior = prorate ? "create_prorations" : "none",
            };
            await subscriptions.UpdateAsync(
                stripeSubscriptionId,
                options,
                cancellationToken: cancellationToken
            );
            return Result.Success();
        }
        catch (StripeException ex)
        {
            return Result.Failure(
                $"Stripe tier change failed: {ex.Message}",
                "SERVICE_UNAVAILABLE"
            );
        }
    }

    public async Task<Result> RefundInvoiceAsync(
        string stripeInvoiceId,
        CancellationToken cancellationToken = default
    )
    {
        if (_client is null)
            return Result.Failure("Stripe billing is not configured.", "SERVICE_UNAVAILABLE");

        try
        {
            // Stripe.net 52 moved the invoice → payment-intent link off the invoice itself: an invoice can
            // carry multiple attempts under Payments, each wrapping a payment-intent/charge/payment-record
            // union. Expand it explicitly and take the successfully-paid attempt's payment-intent id.
            InvoiceGetOptions getOptions = new()
            {
                Expand = ["payments.data.payment.payment_intent"],
            };
            Invoice invoice = await new InvoiceService(_client).GetAsync(
                stripeInvoiceId,
                getOptions,
                cancellationToken: cancellationToken
            );
            string? paymentIntentId = invoice
                .Payments?.Data?.FirstOrDefault(p => p.Status == "paid")
                ?.Payment?.PaymentIntentId;
            if (string.IsNullOrWhiteSpace(paymentIntentId))
                return Result.Failure(
                    "This invoice has no payment intent to refund (unpaid or zero-amount invoice).",
                    "VALIDATION_FAILED"
                );

            RefundCreateOptions options = new() { PaymentIntent = paymentIntentId };
            await new RefundService(_client).CreateAsync(
                options,
                cancellationToken: cancellationToken
            );
            return Result.Success();
        }
        catch (StripeException ex)
        {
            return Result.Failure($"Stripe refund failed: {ex.Message}", "SERVICE_UNAVAILABLE");
        }
    }

    public async Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        string stripeSubscriptionId,
        string returnUrl,
        CancellationToken cancellationToken = default
    )
    {
        if (_client is null)
            return Result.Failure<BillingPortalDto>(
                "Stripe billing is not configured.",
                "SERVICE_UNAVAILABLE"
            );

        try
        {
            // The local record stores the subscription id, not the customer — resolve the customer from it.
            Subscription subscription = await new Stripe.SubscriptionService(_client).GetAsync(
                stripeSubscriptionId,
                cancellationToken: cancellationToken
            );
            Stripe.BillingPortal.SessionCreateOptions options = new()
            {
                Customer = subscription.CustomerId,
                ReturnUrl = returnUrl,
            };
            Stripe.BillingPortal.Session session = await new Stripe.BillingPortal.SessionService(
                _client
            ).CreateAsync(options, cancellationToken: cancellationToken);
            return Result.Success(new BillingPortalDto(session.Url));
        }
        catch (StripeException ex)
        {
            return Result.Failure<BillingPortalDto>(
                $"Stripe billing portal failed: {ex.Message}",
                "SERVICE_UNAVAILABLE"
            );
        }
    }
}
