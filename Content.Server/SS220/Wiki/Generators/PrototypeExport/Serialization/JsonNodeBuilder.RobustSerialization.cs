// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections;
using System.Linq;
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Metadata;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

internal sealed partial class JsonNodeBuilder
{
    private readonly EntityDiffContext _writeContext = new();

    private static Type? GetCustomWriter(Type declared, DataFieldInfo? field)
    {
        // A custom serializer may only validate or read the field.
        var serializer = field?.Attribute.CustomTypeSerializer;
        if (serializer == null || !typeof(ITypeWriter<>).MakeGenericType(declared).IsAssignableFrom(serializer))
            return null;

        return serializer;
    }

    private JsonNode? BuildUsingEngineSerializer(object value, Type declared, Type? writer)
    {
        DataNode node;
        try
        {
            node = writer == null
                ? manager.WriteValue(value.GetType(), value, alwaysWrite: true, context: _writeContext)
                : WriteCustomValue(value, declared, writer);
        }
        catch (Exception e)
        {
            if (value is IEnumerable collection)
            {
                context.ReportWarning("Custom writer failed; using typed collection", value.GetType(), e);
                return BuildCollection(collection, declared);
            }

            if (value is ISelfSerialize self)
            {
                context.ReportWarning("Engine writer failed; using ISelfSerialize", value.GetType(), e);
                return JsonValue.Create(self.Serialize());
            }

            context.ReportError("Unsupported prototype value type", declared, value, e);
            return null;
        }

        if (node is MappingDataNode { Count: 0 } && !DataFieldInspector.IsDataDefinition(value.GetType()))
            context.ReportWarning("Custom writer returned an empty mapping", value.GetType());

        return BuildFromDataNode(node, wrapTag: declared == value.GetType());
    }

    /// <summary>Only the generic WriteValue&lt;T, TWriter&gt; overload accepts a writer type.</summary>
    private DataNode WriteCustomValue(object value, Type declared, Type writer)
    {
        var method = typeof(ISerializationManager).GetMethods().Single(m =>
            m.Name == nameof(ISerializationManager.WriteValue) && m.GetGenericArguments().Length == 2);
        return method.MakeGenericMethod(declared, writer).Invoke(manager, [value, true, _writeContext, false]) as DataNode
            ?? throw new InvalidOperationException($"{writer} returned no data node");
    }

    /// <summary>Unschematized scalars are text; parsing by appearance would corrupt numeric IDs and RSI states.</summary>
    private JsonNode? BuildFromDataNode(DataNode node, bool wrapTag = true)
    {
        if (node.IsNull)
            return null;

        JsonNode? result = node switch
        {
            ValueDataNode scalar => JsonValue.Create(scalar.Value),
            SequenceDataNode sequence => BuildSequence(sequence, typeof(DataNode), false),
            MappingDataNode mapping => BuildMapping(mapping),
            _ => throw new NotSupportedException($"Unknown DataNode: {node.GetType()}"),
        };

        return wrapTag && node.Tag?.StartsWith(TypeTagPrefix, StringComparison.Ordinal) == true
            ? new JsonObject { [node.Tag] = result }
            : result;
    }

    private JsonObject BuildMapping(MappingDataNode mapping)
    {
        var result = new JsonObject();
        foreach (var (key, child) in mapping.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            result.Add(key, Build(child, typeof(DataNode), "." + key));
        }

        return result;
    }
}
