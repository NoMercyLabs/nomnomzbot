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

using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.OpenApi;
using NomNomzBot.Api.Pagination;

namespace NomNomzBot.Api.Extensions;

/// <summary>
/// The published OpenAPI contract. <c>Program.cs</c> and the contract tests both call it, so a test reads the
/// same document the deployed API serves.
/// </summary>
public static class ApiOpenApiExtensions
{
    /// <summary>Owned-id schemas render as ULID strings (not uuid) so the committed contract matches the wire.</summary>
    public static IServiceCollection AddApiOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.CreateSchemaReferenceId = DtoSchemaIdName.Create;
            options.AddSchemaTransformer(new UlidGuidSchemaTransformer());
            options.AddSchemaTransformer(new OpenMapSchemaTransformer());
            options.AddDocumentTransformer(new OmitNullableRequiredDocumentTransformer());
            options.AddOperationTransformer(new ListPaginationOpenApiTransformer());
        });
}
