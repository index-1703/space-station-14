// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport;

/// <summary>Combines loaded data fields with entity localization and server-visible client mappings.</summary>
internal sealed partial class PrototypeJsonBuilder(
    IPrototypeManager prototypes,
    ISerializationManager manager,
    ExportContext context)
{
    private readonly JsonNodeBuilder _nodeBuilder = new(manager, context);

    /// <summary>Builds one prototype, including entity data provided outside its data fields.</summary>
    public JsonObject? BuildPrototype(IPrototype prototype)
    {
        var type = prototype.GetType();
        var path = $"{type.Name}.{prototype.ID}";
        try
        {
            if (_nodeBuilder.Build(prototype, type, path) is not JsonObject result)
                throw new InvalidOperationException("Expected a prototype mapping");

            result[IdDataFieldAttribute.Name] = prototype.ID;
            if (prototype is EntityPrototype entity)
                AddEntityData(entity, result, path);

            return result;
        }
        catch (Exception e)
        {
            context.ReportError("Prototype serialization failed", type, prototype, e, path);
            return null;
        }
    }

    private void AddEntityData(EntityPrototype entity, JsonObject result, string path)
    {
        result.Add("localized", new JsonObject
        {
            ["name"] = entity.Name,
            ["description"] = entity.Description,
            ["suffix"] = entity.EditorSuffix,
        });

        var categories = new JsonArray();
        foreach (var id in entity.Categories.Select(c => c.ID).Order(StringComparer.Ordinal))
        {
            categories.Add(id);
        }

        result.Add("resolvedCategories", categories);
        if (result["components"] is not JsonObject components)
            throw new InvalidOperationException("Expected an entity component registry");

        MergeClientComponentData(entity, components, path);
    }
}
