// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Metadata;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>Serializes typed values first, delegating opaque formats to Robust's writers.</summary>
internal sealed partial class JsonNodeBuilder(ISerializationManager manager, ExportContext context)
{
    internal const string TypeTagPrefix = "!type:";

    private readonly DataFieldInspector _inspector = new();

    /// <summary>Builds one JSON value and tracks its path and references for the duration of the visit.</summary>
    public JsonNode? Build(object? value, Type declared, string segment, DataFieldInfo? field = null)
    {
        if (value == null)
            return null;

        if (context.Depth >= ExportContext.MaxDepth)
        {
            context.ReportError("Maximum serialization depth exceeded", declared, value, suffix: segment);
            return null;
        }

        var entered = false;
        try
        {
            var type = Nullable.GetUnderlyingType(declared) ?? declared;
            if (value is Enum genericEnum && !type.IsEnum)
                return JsonValue.Create(manager.ReflectionManager.GetEnumReference(genericEnum));

            if (TryBuildSimpleValue(value, out var scalar))
                return scalar;

            entered = context.TryEnterValue(segment, declared, value);
            return entered ? BuildValue(value, type, field) : null;
        }
        catch (Exception e)
        {
            context.ReportError("Value serialization failed", declared, value, e, entered ? "" : segment);
            return null;
        }
        finally
        {
            if (entered)
                context.ExitValue(value);
        }
    }

    private JsonNode? BuildValue(object value, Type declared, DataFieldInfo? field)
    {
        switch (value)
        {
            case DataNode node:
                return BuildFromDataNode(node);
            case ComponentRegistry registry:
                return BuildComponentRegistry(registry, field?.Member.DeclaringType != typeof(EntityPrototype));
            case IPrototype reference when context.Depth > 0:
                return JsonValue.Create(reference.ID);
            case ITuple tuple:
                return BuildTuple(tuple);
            case Array array:
                return BuildCollection(array, declared);
        }

        var type = value.GetType();
        if (DataFieldInspector.IsService(type))
            throw new InvalidOperationException("Runtime service in a data field");

        if (IsKeyValuePair(type))
            return BuildKeyValuePair(value);

        // Some data definitions (e.g. GasMixture) also implement IEnumerable.
        var (fields, excluded) = _inspector.Inspect(type);
        JsonNode? result;
        if (fields.Count != 0 || excluded)
            result = BuildDataFields(value, fields);
        else
        {
            var writer = GetCustomWriter(declared, field);
            if (value is IEnumerable collection && (writer == null || !GetCollectionInfo(type).IsCustomMapping))
                return BuildCollection(collection, declared);

            result = BuildUsingEngineSerializer(value, declared, writer);
        }

        if (declared == type || field is { Include: true } || result == null)
            return result;

        var name = type.GetCustomAttribute<SerializedTypeAttribute>()?.SerializeName ?? type.Name;
        return new JsonObject { [TypeTagPrefix + name] = result };
    }

    private JsonObject BuildDataFields(object instance, IReadOnlyList<DataFieldInfo> fields)
    {
        var result = new JsonObject();
        foreach (var field in fields)
        {
            if (!field.Include && result.ContainsKey(field.Name))
                continue;

            object? value = null;
            try
            {
                value = field.GetValue(instance);
                var child = Build(value, field.DeclaredType, "." + field.Name, field);
                if (field.Include)
                    IncludeFields(result, child);
                else
                    result.Add(field.Name, child);
            }
            catch (Exception e)
            {
                context.ReportError("Data field read failed", field.DeclaredType, value, e, "." + field.Name);
            }
        }

        return result;
    }

    private static void IncludeFields(JsonObject target, JsonNode? child)
    {
        if (child == null)
            return;

        if (child is not JsonObject mapping)
            throw new InvalidOperationException("IncludeDataField requires a mapping");

        // JsonNode can have only one parent. Detach entries before flattening them.
        var entries = mapping.ToArray();
        mapping.Clear();
        foreach (var (name, entry) in entries)
        {
            target.TryAdd(name, entry);
        }
    }

    private JsonObject BuildComponentRegistry(ComponentRegistry components, bool sort)
    {
        var result = new JsonObject();
        // EntityPrototype components are sorted after merging client data.
        var names = sort ? components.Keys.Order(StringComparer.Ordinal) : components.Keys.AsEnumerable();
        foreach (var name in names)
        {
            var component = components[name].Component;
            result.Add(name, Build(component, component.GetType(), "." + name));
        }

        return result;
    }
}
