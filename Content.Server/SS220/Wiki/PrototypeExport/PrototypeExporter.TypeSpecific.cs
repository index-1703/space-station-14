// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text.Json.Nodes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.SS220.Wiki.PrototypeExport;

internal sealed partial class PrototypeExporter
{
    /// <summary>
    /// Prepares type-specific serialization before the standard prototype writer runs.
    /// </summary>
    private void ConfigurePrototypeSerialization(IPrototype prototype, ISerializationContext context)
    {
        switch (prototype)
        {
            case EntityPrototype entityPrototype:
                ConfigureEntitySerialization(entityPrototype, context);
                break;
        }
    }

    /// <summary>
    /// Dispatches JSON customization by prototype type, leaving other kinds unchanged.
    /// </summary>
    private void CustomizePrototypeData(IPrototype prototype, JsonNode? data, ISerializationContext context)
    {
        switch (prototype)
        {
            case EntityPrototype entityPrototype:
                CustomizeEntityData(entityPrototype, (JsonObject) data!, context);
                break;
        }
    }

    /// <summary>
    /// Sets a custom field, warning about existing keys (including null values) without failing the export.
    /// The custom value takes precedence over the standard serialized value.
    /// </summary>
    private void SetCustomField(IPrototype prototype, JsonObject data, string fieldName, JsonNode? value)
    {
        if (data.ContainsKey(fieldName))
        {
            _log.Warning("Prototype {Id} of type {Type} already contains field {Field}; replacing it during customization",
                prototype.ID, prototype.GetType().Name, fieldName);
        }

        data[fieldName] = value;
    }
}
