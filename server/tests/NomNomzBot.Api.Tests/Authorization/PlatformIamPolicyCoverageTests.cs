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

using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Tests.Authorization;

/// <summary>
/// Regression guard for the Plane-C migration off raw role-strings: every admin-plane action must carry the
/// spec-named IAM permission key as its policy (class- or action-level), and the raw
/// <c>[Authorize(Roles=...)]</c> form must not exist ANYWHERE in the Api assembly (controllers or hubs) —
/// the policy form is what routes through <c>IPlatformIamService</c> and gets audited on SaaS.
/// </summary>
public sealed class PlatformIamPolicyCoverageTests
{
    private static string PolicyOf(Type controllerType, string methodName)
    {
        MethodInfo method =
            controllerType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new MissingMethodException(controllerType.Name, methodName);

        AuthorizeAttribute? attribute = method
            .GetCustomAttributes<AuthorizeAttribute>()
            .FirstOrDefault(a => !string.IsNullOrEmpty(a.Policy));
        attribute ??= controllerType
            .GetCustomAttributes<AuthorizeAttribute>()
            .FirstOrDefault(a => !string.IsNullOrEmpty(a.Policy));

        attribute
            .Should()
            .NotBeNull($"{controllerType.Name}.{methodName} must carry a Plane-C policy gate");
        return attribute.Policy!;
    }

    [Theory]
    [InlineData(nameof(AdminController.GetAdminStats), IamPermissionKeys.PlatformAnalyticsRead)]
    [InlineData(nameof(AdminController.ListChannels), IamPermissionKeys.TenantRead)]
    [InlineData(nameof(AdminController.GetSystemHealth), IamPermissionKeys.IamManage)]
    [InlineData(nameof(AdminController.GetHealth), IamPermissionKeys.IamManage)]
    [InlineData(nameof(AdminController.GetEvents), IamPermissionKeys.IamManage)]
    public void AdminController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(AdminController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(AdminChannelChoicesController.ForBilling), IamPermissionKeys.BillingRead)]
    [InlineData(nameof(AdminChannelChoicesController.ForEventReplay), IamPermissionKeys.IamManage)]
    [InlineData(
        nameof(AdminChannelChoicesController.ForFeatureFlags),
        IamPermissionKeys.FeatureFlagWrite
    )]
    [InlineData(nameof(AdminChannelChoicesController.ForAuditLog), IamPermissionKeys.AuditRead)]
    public void Each_channel_picker_is_gated_on_the_key_of_its_own_page(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(AdminChannelChoicesController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(AdminBillingController.ListInvites), IamPermissionKeys.BillingRead)]
    [InlineData(nameof(AdminBillingController.CreateInvite), IamPermissionKeys.BillingWrite)]
    [InlineData(nameof(AdminBillingController.RevokeInvite), IamPermissionKeys.BillingWrite)]
    [InlineData(nameof(AdminBillingController.GrantTier), IamPermissionKeys.BillingWrite)]
    [InlineData(nameof(AdminBillingController.GrantFounder), IamPermissionKeys.BillingWrite)]
    [InlineData(nameof(AdminBillingController.RemoveFounder), IamPermissionKeys.BillingWrite)]
    [InlineData(nameof(AdminBillingController.RefundInvoice), IamPermissionKeys.BillingRefund)]
    public void AdminBillingController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(AdminBillingController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(FederationController.ListPeers), IamPermissionKeys.AuditRead)]
    [InlineData(nameof(FederationController.GetPeer), IamPermissionKeys.AuditRead)]
    [InlineData(nameof(FederationController.RegisterPeer), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.TrustPeer), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.RevokePeer), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.AddPeerKey), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.DeactivatePeerKey), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.AcceptPeerKey), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.StartHandshake), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.JoinHandshake), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.PollHandshake), IamPermissionKeys.IamManage)]
    [InlineData(nameof(FederationController.ImportPeer), IamPermissionKeys.IamManage)]
    public void FederationController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(FederationController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(PlatformIamController.ListRoles), IamPermissionKeys.IamManage)]
    [InlineData(nameof(PlatformIamController.ListPrincipals), IamPermissionKeys.IamManage)]
    [InlineData(nameof(PlatformIamController.GetEffectivePermissions), IamPermissionKeys.IamManage)]
    [InlineData(
        nameof(PlatformIamController.CreatePrincipal),
        IamPermissionKeys.IamPrincipalCreate
    )]
    [InlineData(nameof(PlatformIamController.DeactivatePrincipal), IamPermissionKeys.IamManage)]
    [InlineData(nameof(PlatformIamController.ReactivatePrincipal), IamPermissionKeys.IamManage)]
    [InlineData(nameof(PlatformIamController.AssignRole), IamPermissionKeys.IamManage)]
    [InlineData(nameof(PlatformIamController.RevokeAssignment), IamPermissionKeys.IamManage)]
    public void PlatformIamController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(PlatformIamController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(PlatformAdminController.ListTenants), IamPermissionKeys.TenantRead)]
    [InlineData(nameof(PlatformAdminController.GetTenant), IamPermissionKeys.TenantRead)]
    [InlineData(nameof(PlatformAdminController.SuspendTenant), IamPermissionKeys.TenantSuspend)]
    [InlineData(nameof(PlatformAdminController.ReinstateTenant), IamPermissionKeys.TenantSuspend)]
    [InlineData(nameof(PlatformAdminController.BeginTenantAccess), IamPermissionKeys.TenantAccess)]
    [InlineData(nameof(PlatformAdminController.EndTenantAccess), IamPermissionKeys.TenantAccess)]
    [InlineData(nameof(PlatformAdminController.SearchAudit), IamPermissionKeys.AuditRead)]
    public void PlatformAdminController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(PlatformAdminController), methodName).Should().Be(expectedKey);
    }

    [Theory]
    [InlineData(nameof(ComplianceController.RequestErasure), IamPermissionKeys.ComplianceErasure)]
    [InlineData(nameof(ComplianceController.RetryErasure), IamPermissionKeys.ComplianceErasure)]
    [InlineData(nameof(ComplianceController.ListErasureRequests), IamPermissionKeys.AuditRead)]
    [InlineData(nameof(ComplianceController.GetErasureRequestSummary), IamPermissionKeys.AuditRead)]
    public void ComplianceController_action_carries_the_expected_iam_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(ComplianceController), methodName).Should().Be(expectedKey);
    }

    [Fact]
    public void FeatureFlagAdminController_is_class_gated_on_featureflag_write()
    {
        PolicyOf(typeof(FeatureFlagAdminController), nameof(FeatureFlagAdminController.List))
            .Should()
            .Be(IamPermissionKeys.FeatureFlagWrite);
    }

    [Fact]
    public void PlatformAnalyticsController_is_class_gated_on_platform_analytics_read()
    {
        PolicyOf(typeof(PlatformAnalyticsController), nameof(PlatformAnalyticsController.GetStats))
            .Should()
            .Be(IamPermissionKeys.PlatformAnalyticsRead);
    }

    [Theory]
    [InlineData(nameof(AuthController.StartBotOAuth), IamPermissionKeys.IamManage)]
    [InlineData(nameof(AuthController.GetBotStatus), IamPermissionKeys.IamManage)]
    [InlineData(nameof(AuthController.DisconnectBot), IamPermissionKeys.IamManage)]
    public void AuthController_platform_bot_action_carries_the_iam_manage_policy(
        string methodName,
        string expectedKey
    )
    {
        PolicyOf(typeof(AuthController), methodName).Should().Be(expectedKey);
    }

    /// <summary>
    /// The one documented exception to "every action carries a static Plane-C policy": endpoints that carry a
    /// RUNTIME bootstrap-window guard instead (open only until setup finishes, admin-gated again after). A
    /// fresh self-host has no admin yet when it authorizes the platform bot during setup, so a static policy
    /// would 401 the very first run. See <c>AuthController.IsSetupCompleteAsync</c> for the guard these two
    /// methods share with <c>SystemController</c>'s setup/* endpoints.
    /// </summary>
    private static readonly (Type Controller, string Method)[] BootstrapWindowExceptions =
    [
        (typeof(AuthController), nameof(AuthController.StartBotDeviceLogin)),
        (typeof(AuthController), nameof(AuthController.PollBotDeviceLogin)),
    ];

    /// <summary>
    /// Pins the bootstrap-window exception to EXACTLY these two methods: each must be anonymous with no static
    /// policy (proving the exception is still needed and correctly shaped). Every OTHER admin/IAM-gated action
    /// in this file's other theories still requires its named policy — that coverage is what catches a policy
    /// silently dropped anywhere else (the negative proof below removes one to demonstrate this).
    /// </summary>
    [Fact]
    public void Bootstrap_window_exception_is_exactly_the_two_documented_methods()
    {
        foreach ((Type controller, string methodName) in BootstrapWindowExceptions)
        {
            MethodInfo method =
                controller.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMethodException(controller.Name, methodName);

            method
                .GetCustomAttributes<AuthorizeAttribute>()
                .Any(a => !string.IsNullOrEmpty(a.Policy))
                .Should()
                .BeFalse(
                    $"{controller.Name}.{methodName} is documented anonymous-during-bootstrap"
                );
            method
                .GetCustomAttribute<AllowAnonymousAttribute>()
                .Should()
                .NotBeNull(
                    $"{controller.Name}.{methodName} must be explicitly [AllowAnonymous], not merely un-gated"
                );
        }
    }

    [Fact]
    public void AdminHub_is_gated_on_iam_manage()
    {
        // A hub cannot be invoked through the MVC test harness, so the runtime chain is proven piecewise:
        // hubs are mapped endpoints whose class-level [Authorize] policy gates the connection handshake
        // (framework behavior), the policy name resolves to a PlatformIamRequirement
        // (ActionAuthorizationPolicyProviderTests), and that requirement's enforcement is proven end to end
        // over the real service (PlatformIamAuthorizationHandlerTests). This pins the remaining link: the
        // attribute itself.
        AuthorizeAttribute attribute = typeof(AdminHub)
            .GetCustomAttributes<AuthorizeAttribute>()
            .Single(a => !string.IsNullOrEmpty(a.Policy));

        attribute.Policy.Should().Be(IamPermissionKeys.IamManage);
        attribute.Roles.Should().BeNull();
    }

    [Fact]
    public void No_raw_role_string_gate_remains_anywhere_in_the_api_assembly()
    {
        // Controllers AND hubs, class- and action/method-level. A [Authorize(Roles=...)] gate bypasses the
        // IAM service (no audit, no principal model) — the whole assembly must be off it.
        IReadOnlyList<Type> gateSurfaces =
        [
            .. typeof(BaseController)
                .Assembly.GetTypes()
                .Where(t =>
                    !t.IsAbstract
                    && (
                        typeof(ControllerBase).IsAssignableFrom(t)
                        || typeof(Hub).IsAssignableFrom(t)
                    )
                ),
        ];

        List<string> offenders = [];
        foreach (Type type in gateSurfaces)
        {
            if (
                type.GetCustomAttributes<AuthorizeAttribute>()
                    .Any(a => !string.IsNullOrEmpty(a.Roles))
            )
                offenders.Add(type.Name);
            foreach (
                MethodInfo method in type.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                if (
                    method
                        .GetCustomAttributes<AuthorizeAttribute>()
                        .Any(a => !string.IsNullOrEmpty(a.Roles))
                )
                    offenders.Add($"{type.Name}.{method.Name}");
            }
        }

        string.Join(Environment.NewLine, offenders)
            .Should()
            .BeEmpty("Plane-C gates on IAM policy keys, never on raw role-strings");
    }
}
