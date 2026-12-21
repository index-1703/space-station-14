// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Fields;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>
/// Serializes prototype instances using only their data definition fields.
/// Runtime-only properties and fields are never written.
/// </summary>
internal sealed class PrototypeJsonSerializer
{
    private readonly PrototypeValueSerializer _valueSerializer;

    public PrototypeJsonSerializer(
        ISawmill sawmill,
        PrototypeSerializationOptions? options = null)
    {
        var resolvedOptions = options ?? PrototypeSerializationOptions.Default;
        var dataFieldInspector = new PrototypeDataFieldInspector();
        _valueSerializer = new PrototypeValueSerializer(
            dataFieldInspector,
            resolvedOptions,
            sawmill);
    }

    public JsonObject SerializePrototype(IPrototype prototype)
    {
        return _valueSerializer.SerializePrototype(prototype);
    }
}
