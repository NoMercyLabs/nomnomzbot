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

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace NomNomzBot.Api.OpenApi;

/// <summary>
/// Removes nullable properties from <c>required</c>. The API serializes with
/// <c>DefaultIgnoreCondition = WhenWritingNull</c>, so a null field is left out of the JSON; listing it as required
/// made the generated TypeScript types claim the field is always present. A nullable property is either typed
/// with the <c>null</c> flag (<c>["null", "string"]</c>) or a <c>oneOf</c>/<c>anyOf</c> that has a <c>null</c> branch.
/// It runs on the document: the generator wraps a nullable object reference in that branch only after the schema
/// transformers have run.
/// </summary>
public sealed class OmitNullableRequiredDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        IEnumerable<IOpenApiSchema> schemas = document.Components?.Schemas?.Values ?? [];
        foreach (IOpenApiSchema schema in schemas)
            OmitNullableFromRequired(schema);

        return Task.CompletedTask;
    }

    private static void OmitNullableFromRequired(IOpenApiSchema schema)
    {
        if (schema is not { Required: { Count: > 0 } required, Properties.Count: > 0 })
            return;

        foreach (KeyValuePair<string, IOpenApiSchema> property in schema.Properties)
            if (AcceptsNull(property.Value))
                required.Remove(property.Key);
    }

    private static bool AcceptsNull(IOpenApiSchema property) =>
        property.Type is { } type && type.HasFlag(JsonSchemaType.Null)
        || HasNullBranch(property.OneOf)
        || HasNullBranch(property.AnyOf);

    private static bool HasNullBranch(IList<IOpenApiSchema>? branches) =>
        branches is not null && branches.Any(branch => branch.Type == JsonSchemaType.Null);
}
