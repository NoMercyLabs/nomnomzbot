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
using NomNomzBot.Application.Abstractions.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Builds a controller from its public constructor, so a test names only the dependencies it cares about and a
/// new constructor parameter does not break it.
/// </summary>
internal static class ControllerRig
{
    /// <summary>
    /// Each parameter takes the first given object that fits its type; every other one gets a default. A given
    /// object that fits no parameter throws, so a wrong dependency cannot pass silently.
    /// </summary>
    public static TController Build<TController>(params object[] given)
    {
        ConstructorInfo constructor = typeof(TController).GetConstructors().Single();
        List<object> unused = [.. given];
        object[] arguments = constructor
            .GetParameters()
            .Select(parameter => Take(unused, parameter.ParameterType) ?? Default(parameter))
            .ToArray();

        if (unused.Count > 0)
            throw new ArgumentException(
                $"{typeof(TController).Name} has no parameter for: "
                    + string.Join(", ", unused.Select(item => item.GetType().Name))
            );

        return (TController)constructor.Invoke(arguments);
    }

    private static object? Take(List<object> unused, Type type)
    {
        object? match = unused.Find(type.IsInstanceOfType);
        if (match is not null)
            unused.Remove(match);
        return match;
    }

    private static object Default(ParameterInfo parameter)
    {
        Type type = parameter.ParameterType;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        if (type == typeof(TimeProvider))
            return TimeProvider.System;
        if (type == typeof(IApplicationDbContext))
            return ApiTestDbContext.New();
        if (type.IsInterface)
            return Substitute.For([type], []);

        throw new NotSupportedException($"No default for a {type.Name} parameter: pass one.");
    }
}
