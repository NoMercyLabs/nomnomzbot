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

using System.Text.Json;
using System.Text.Json.Serialization;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Where the raw capability lists go. The folder comes from <c>NNZ_CAPABILITY_RAW_DIR</c>; when it is not set
/// the extract tests do nothing, so a normal test run never writes a file.
/// </summary>
public static class CapabilityDump
{
    public const string DirVariable = "NNZ_CAPABILITY_RAW_DIR";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>The dump folder, or null when the variable is not set (the test then returns early).</summary>
    public static string? Directory
    {
        get
        {
            string? dir = Environment.GetEnvironmentVariable(DirVariable);
            return string.IsNullOrWhiteSpace(dir) ? null : dir;
        }
    }

    public static void Write(string fileName, object value)
    {
        string dir = Directory ?? throw new InvalidOperationException($"{DirVariable} is not set.");
        System.IO.Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, fileName), JsonSerializer.Serialize(value, Options));
    }

    /// <summary>A readable type name, with generic arguments spelled out.</summary>
    public static string TypeName(Type type)
    {
        if (type.IsGenericParameter)
            return type.Name;
        if (type.IsArray)
            return TypeName(type.GetElementType()!) + "[]";
        Type? underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
            return TypeName(underlying) + "?";
        if (!type.IsGenericType)
            return type.Name;
        string tick = type.Name.Split('`')[0];
        return tick + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
    }

    /// <summary>Walks up from the test binaries to the repo's <c>server/</c> folder.</summary>
    public static string ServerRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "openapi", "v1.json")))
                return dir.FullName;
            string nested = Path.Combine(dir.FullName, "server", "openapi", "v1.json");
            if (File.Exists(nested))
                return Path.Combine(dir.FullName, "server");
            dir = dir.Parent;
        }
        throw new FileNotFoundException(
            "server/openapi/v1.json not found above the test binaries."
        );
    }
}
