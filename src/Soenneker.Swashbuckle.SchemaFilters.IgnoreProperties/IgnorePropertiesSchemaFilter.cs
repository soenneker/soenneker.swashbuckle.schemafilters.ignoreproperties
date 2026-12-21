using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using Soenneker.Swashbuckle.Attributes.IgnoreProperty;
using System;
using System.Linq;

namespace Soenneker.Swashbuckle.SchemaFilters.IgnoreProperties;

/// <summary>
/// A schema filter that removes properties from Swagger/OpenAPI documentation 
/// if they are marked with the <see cref="OpenApiIgnoreProperty"/>.
/// </summary>
/// <remarks>
/// This only affects schema generation for Swagger and has no impact on runtime serialization.
/// </remarks>
public sealed class IgnorePropertiesSchemaFilter : ISchemaFilter
{
    private static readonly ConditionalWeakTable<Type, string[]> _cache = new();
    private readonly Func<Type, string[]>? _discover;
    private readonly Dictionary<Type, string[]>? _ignoredNames;

    /// <summary>Discovers ignored properties at runtime.</summary>
    [RequiresUnreferencedCode("Runtime schema discovery requires preserved properties. Supply explicit ignored JSON names when trimming.")]
    public IgnorePropertiesSchemaFilter() => _discover = static type => _cache.GetValue(type, Discover);

    /// <summary>Uses an explicit type-to-ignored-JSON-names map without reflection.</summary>
    public IgnorePropertiesSchemaFilter(IReadOnlyDictionary<Type, IReadOnlyList<string>> ignoredNames)
    {
        ArgumentNullException.ThrowIfNull(ignoredNames);
        if (ignoredNames.GetType() == typeof(Dictionary<Type, IReadOnlyList<string>>))
        {
            _ignoredNames = new Dictionary<Type, string[]>(ignoredNames.Count);
            foreach (var pair in (Dictionary<Type, IReadOnlyList<string>>)ignoredNames)
                _ignoredNames.Add(pair.Key, pair.Value.ToArray());
        }
        else
            _ignoredNames = ignoredNames.ToDictionary(static pair => pair.Key, static pair => pair.Value.ToArray());
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved properties.")]
    private static string[] Discover(Type type) => type.GetProperties()
        .Where(property => property.GetCustomAttribute<OpenApiIgnoreProperty>() is not null)
        .Select(property => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? property.Name).ToArray();

    /// <summary>
    /// Applies the filter by removing properties from the generated OpenAPI schema
    /// that have the <see cref="OpenApiIgnoreProperty"/>.
    /// </summary>
    /// <param name="schema">The OpenAPI schema being generated.</param>
    /// <param name="context">The context for schema generation, including the target type.</param>
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema mutable || mutable.Properties == null)
            return;

        string[]? names;
        if (_ignoredNames is null)
            names = _discover!(context.Type);
        else if (!_ignoredNames.TryGetValue(context.Type, out names))
            return;

        foreach (string jsonName in names)
        {
            if (mutable.Properties.Remove(jsonName))
                continue;

            if (mutable.Properties.GetType() == typeof(Dictionary<string, IOpenApiSchema>))
            {
                var properties = (Dictionary<string, IOpenApiSchema>)mutable.Properties;
                foreach (var property in properties)
                {
                    if (string.Equals(property.Key, jsonName, StringComparison.OrdinalIgnoreCase))
                    {
                        properties.Remove(property.Key);
                        break;
                    }
                }
                continue;
            }

            foreach (string name in mutable.Properties.Keys)
            {
                if (!string.Equals(name, jsonName, StringComparison.OrdinalIgnoreCase))
                    continue;

                mutable.Properties.Remove(name);
                break;
            }
        }
    }
}
