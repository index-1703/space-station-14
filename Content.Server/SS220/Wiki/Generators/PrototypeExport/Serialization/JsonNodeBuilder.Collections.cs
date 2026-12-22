// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

internal sealed partial class JsonNodeBuilder
{
    // JSON wrappers for type tags and dictionary entries add levels beyond the data depth.
    private static readonly JsonSerializerOptions SortKeyOptions = new() { MaxDepth = ExportContext.MaxDepth * 4 };

    private readonly Dictionary<Type, (Type Element, Type? Dictionary, bool IsSet, bool IsCustomMapping)> _collections = new();

    private JsonNode BuildCollection(IEnumerable items, Type declared)
    {
        if (items is Array { Rank: > 1 } array)
            return BuildArrayDimension(array, new int[array.Rank], 0);

        var runtime = GetCollectionInfo(items.GetType());
        var contract = GetCollectionInfo(declared);
        var element = contract.Element == typeof(object) ? runtime.Element : contract.Element;

        if (items is Array)
            return BuildSequence(items, element, false);

        if (runtime.Dictionary != null)
        {
            var types = (contract.Dictionary ?? runtime.Dictionary).GenericTypeArguments;
            return BuildDictionary(items, types[0], types[1]);
        }

        if (items is IDictionary)
            return BuildDictionary(items, typeof(object), typeof(object));

        if (runtime.IsCustomMapping && IsKeyValuePair(element))
            return BuildDictionary(items, element.GenericTypeArguments[0], element.GenericTypeArguments[1]);

        return BuildSequence(items, element, runtime.IsSet);
    }

    private (Type Element, Type? Dictionary, bool IsSet, bool IsCustomMapping) GetCollectionInfo(Type type)
    {
        if (_collections.TryGetValue(type, out var info))
            return info;

        var interfaces = type.GetInterfaces().Append(type).Where(t => t.IsGenericType).ToArray();
        var element = type.GetElementType() ?? FindInterface(interfaces, typeof(IEnumerable<>))?.GenericTypeArguments[0] ?? typeof(object);
        var dictionary = FindInterface(interfaces, typeof(IDictionary<,>), typeof(IReadOnlyDictionary<,>));
        var isSet = FindInterface(interfaces, typeof(ISet<>), typeof(IReadOnlySet<>), typeof(IImmutableSet<>)) != null;

        // NPCBlackboard and TtsVoicePreferences expose only a pair enumerator.
        // Ordinary collections of pairs must retain their sequence semantics.
        var customMapping = IsKeyValuePair(element) && !type.IsAssignableTo(typeof(ICollection)) &&
                            FindInterface(interfaces, typeof(ICollection<>), typeof(IReadOnlyCollection<>)) == null;

        info = (element, dictionary, isSet, customMapping);
        _collections.Add(type, info);
        return info;
    }

    private static Type? FindInterface(Type[] interfaces, params Type[] definitions)
    {
        return interfaces.FirstOrDefault(t => definitions.Contains(t.GetGenericTypeDefinition()));
    }

    private static bool IsKeyValuePair(Type type)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);
    }

    private JsonObject BuildKeyValuePair(object pair)
    {
        var (key, value) = ReadPair(pair);
        var types = pair.GetType().GenericTypeArguments;
        return new JsonObject
        {
            ["key"] = Build(key, types[0], ".key"),
            ["value"] = Build(value, types[1], ".value"),
        };
    }

    private static (object? Key, object? Value) ReadPair(object pair)
    {
        var type = pair.GetType();
        if (!IsKeyValuePair(type))
            throw new InvalidOperationException($"Expected a key-value pair, got {type}");

        return (type.GetProperty("Key")?.GetValue(pair), type.GetProperty("Value")?.GetValue(pair));
    }

    private JsonArray BuildSequence(IEnumerable items, Type element, bool sort)
    {
        var nodes = items.Cast<object?>().Select((item, index) => Build(item, element, $"[{index}]"));
        if (sort)
            nodes = nodes.OrderBy(GetCanonicalSortKey, StringComparer.Ordinal);

        return new JsonArray(nodes.ToArray());
    }

    private static string GetCanonicalSortKey(JsonNode? node)
    {
        return node?.ToJsonString(SortKeyOptions) ?? "null";
    }

    private JsonArray BuildArrayDimension(Array array, int[] indices, int dimension)
    {
        var result = new JsonArray();
        var element = array.GetType().GetElementType() ?? typeof(object);
        for (var i = array.GetLowerBound(dimension); i <= array.GetUpperBound(dimension); i++)
        {
            indices[dimension] = i;
            result.Add(dimension + 1 < array.Rank
                ? BuildArrayDimension(array, indices, dimension + 1)
                : Build(array.GetValue(indices), element, $"[{string.Join(',', indices)}]"));
        }

        return result;
    }

    private JsonArray BuildTuple(ITuple tuple)
    {
        var result = new JsonArray();
        var args = tuple.GetType().GenericTypeArguments;
        var argument = 0;
        // ITuple already flattens Rest; only the declared generic arguments are still nested.
        for (var i = 0; i < tuple.Length; i++)
        {
            if (argument == 7 && args.Length == 8)
            {
                args = args[7].GenericTypeArguments;
                argument = 0;
            }

            var declared = argument < args.Length ? args[argument++] : typeof(object);
            result.Add(Build(tuple[i], declared, $"[{i}]"));
        }

        return result;
    }

    private static IEnumerable<(object Key, object? Value)> EnumerateDictionaryEntries(IEnumerable items)
    {
        if (items is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                yield return (entry.Key, entry.Value);
            }

            yield break;
        }

        foreach (var pair in items)
        {
            var (key, value) = ReadPair(pair);
            if (key == null)
                throw new InvalidOperationException("Expected a dictionary entry with a non-null key");

            yield return (key, value);
        }
    }

    /// <summary>Use typed pairs when a JSON property name cannot uniquely encode the key.</summary>
    private JsonNode BuildDictionary(IEnumerable items, Type keyType, Type valueType)
    {
        var entries = new List<(string Name, Type Type, JsonNode? Key, JsonNode? Value)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var pairs = false;
        foreach (var (key, value) in EnumerateDictionaryEntries(items))
        {
            var node = Build(key, keyType, $".keys[{entries.Count}]");
            var name = node is JsonValue scalar && scalar.TryGetValue<string>(out var text) ? text : GetCanonicalSortKey(node);
            pairs |= node is not JsonValue || !names.Add(name);
            entries.Add((name, key.GetType(), node, Build(value, valueType, "." + name)));
        }

        if (!pairs)
        {
            var result = new JsonObject();
            foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                result.Add(entry.Name, entry.Value);
            }

            return result;
        }

        var array = new JsonArray();
        foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.Ordinal)
                     .ThenBy(e => e.Type.Name, StringComparer.Ordinal).ThenBy(e => GetCanonicalSortKey(e.Value), StringComparer.Ordinal))
        {
            array.Add(new JsonObject { ["keyType"] = entry.Type.Name, ["key"] = entry.Key, ["value"] = entry.Value });
        }

        return array;
    }
}
