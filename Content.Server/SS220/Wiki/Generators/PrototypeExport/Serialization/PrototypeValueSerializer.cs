// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Fields;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Types;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>
/// Recursively creates JSON nodes for prototype data fields and complex values.
/// </summary>
internal sealed class PrototypeValueSerializer
{
    private readonly PrototypeDataFieldInspector _dataFieldInspector;
    private readonly PrototypeSerializationOptions _options;
    private readonly ISawmill _sawmill;
    private readonly HashSet<Type> _warnedFallbackTypes = new();

    public PrototypeValueSerializer(
        PrototypeDataFieldInspector dataFieldInspector,
        PrototypeSerializationOptions options,
        ISawmill sawmill)
    {
        _dataFieldInspector = dataFieldInspector;
        _options = options;
        _sawmill = sawmill;
    }

    internal JsonObject SerializePrototype(IPrototype prototype)
    {
        var context = new PrototypeSerializationContext(_options);
        return SerializeObject(prototype, 0, context, writeTypeTag: false, id: prototype.ID)!;
    }

    private JsonObject? SerializeObject(
        object instance,
        int fieldDepth,
        PrototypeSerializationContext context,
        bool writeTypeTag,
        string? id = null)
    {
        if (!context.TryEnter(instance))
            return null;

        try
        {
            var result = new JsonObject();
            var written = new HashSet<string>(StringComparer.Ordinal);

            if (id != null)
            {
                result[_options.IdPropertyName] = JsonValue.Create(id);
                written.Add(_options.IdPropertyName);
            }

            SerializeDataFieldsInto(instance, result, written, fieldDepth, context);
            return writeTypeTag ? WrapTypeTag(instance.GetType(), result) : result;
        }
        finally
        {
            context.Exit(instance);
        }
    }

    private void SerializeDataFieldsInto(
        object instance,
        JsonObject target,
        HashSet<string> written,
        int depth,
        PrototypeSerializationContext context)
    {
        var runtimeType = instance.GetType();
        var fields = _dataFieldInspector.GetDataFields(runtimeType);

        foreach (var field in fields)
        {
            object? value;
            try
            {
                value = field.GetValue(instance);
            }
            catch
            {
                continue;
            }

            if (value == null)
                continue;

            if (field.Include)
            {
                if (value is string || value.GetType().IsValueType || value is IEnumerable)
                    continue;

                if (!context.TryEnter(value))
                    continue;

                try
                {
                    SerializeDataFieldsInto(value, target, written, depth + 1, context);
                }
                finally
                {
                    context.Exit(value);
                }

                continue;
            }

            if (!written.Add(field.Name))
                continue;

            target[field.Name] = SerializeValue(value, field.DeclaredType, depth + 1, context);
        }
    }

    private JsonObject? SerializeDataObject(
        object value,
        int depth,
        PrototypeSerializationContext context,
        bool writeTypeTag)
    {
        return SerializeObject(value, depth + 1, context, writeTypeTag);
    }

    private JsonNode? SerializeValue(object? value, Type declaredType, int depth, PrototypeSerializationContext context)
    {
        if (value == null)
            return null;

        declaredType = Nullable.GetUnderlyingType(declaredType) ?? declaredType;

        var runtimeType = value.GetType();

        var scalar = PrototypeScalarSerializer.TrySerializeScalar(value, runtimeType);
        if (scalar != null)
            return scalar;

        if (PrototypeValueTypeClassifier.IsTupleType(runtimeType) && value is ITuple tuple)
            return SerializeTuple(tuple, runtimeType, declaredType, depth, context);

        if (runtimeType.IsGenericType && runtimeType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            return SerializeKeyValuePair(value, runtimeType, depth, context);

        if (value is SpriteSpecifier spriteSpecifier)
            return SerializeSpriteSpecifier(spriteSpecifier, declaredType);

        if (value is ComponentRegistry componentRegistry)
            return SerializeComponentRegistry(componentRegistry, depth, context);

        if (depth >= _options.MaxDepth)
        {
            WarnUnhandledType(runtimeType, declaredType);
            return JsonValue.Create(PrototypeScalarSerializer.SafeToString(value));
        }

        if (PrototypeValueTypeClassifier.TryGetDictionaryTypes(declaredType, out var keyType, out var valueType) ||
            PrototypeValueTypeClassifier.TryGetDictionaryTypes(runtimeType, out keyType, out valueType))
        {
            return SerializeDictionary(value, keyType, valueType, depth, context);
        }

        if (value is IEnumerable enumerable)
            return SerializeCollection(enumerable, declaredType, runtimeType, depth, context);

        var fields = _dataFieldInspector.GetDataFields(runtimeType);
        var isDataObject = fields.Length > 0 || _dataFieldInspector.IsDataDefinitionType(runtimeType);
        var isPolymorphicMarker = declaredType != runtimeType &&
                                  (declaredType.IsInterface || declaredType.IsAbstract || declaredType.IsClass);

        if (!isDataObject && !isPolymorphicMarker)
            WarnUnhandledType(runtimeType, declaredType);

        return SerializeDataObject(value, depth, context, writeTypeTag: declaredType != runtimeType);
    }

    private JsonObject WrapTypeTag(Type runtimeType, JsonNode value)
    {
        return new JsonObject
        {
            [_options.TypeTagPrefix + runtimeType.Name] = value,
        };
    }

    private JsonObject SerializeComponentRegistry(
        ComponentRegistry registry,
        int depth,
        PrototypeSerializationContext context)
    {
        var result = new JsonObject();

        foreach (var (name, entry) in registry.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var component = entry.Component;
            result[name] = component == null
                ? null
                : SerializeDataObject(component, depth, context, writeTypeTag: false);
        }

        return result;
    }

    private JsonNode? SerializeSpriteSpecifier(SpriteSpecifier value, Type declaredType)
    {
        switch (value)
        {
            case SpriteSpecifier.Texture texture:
                return JsonValue.Create(texture.TexturePath.ToString());

            case SpriteSpecifier.Rsi rsi:
            {
                var result = new JsonObject
                {
                    ["sprite"] = JsonValue.Create(rsi.RsiPath.ToString()),
                    ["state"] = JsonValue.Create(rsi.RsiState),
                };
                return declaredType != typeof(SpriteSpecifier.Rsi)
                    ? WrapTypeTag(rsi.GetType(), result)
                    : result;
            }

            case SpriteSpecifier.EntityPrototype entityPrototype:
            {
                var result = new JsonObject
                {
                    ["entity"] = JsonValue.Create(entityPrototype.EntityPrototypeId),
                };
                return declaredType != typeof(SpriteSpecifier.EntityPrototype)
                    ? WrapTypeTag(entityPrototype.GetType(), result)
                    : result;
            }

            default:
                return JsonValue.Create(PrototypeScalarSerializer.SafeToString(value));
        }
    }

    private JsonObject SerializeDictionary(
        object value,
        Type keyType,
        Type valueType,
        int depth,
        PrototypeSerializationContext context)
    {
        var entries = new List<(string Key, object? Value)>();

        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                if (entry.Key == null)
                    continue;
                entries.Add((PrototypeScalarSerializer.FormatDictionaryKey(entry.Key, keyType), entry.Value));
            }
        }
        else if (value is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item == null)
                    continue;

                var itemType = item.GetType();
                var key = itemType.GetProperty("Key")?.GetValue(item);
                if (key == null)
                    continue;

                var entryValue = itemType.GetProperty("Value")?.GetValue(item);
                entries.Add((PrototypeScalarSerializer.FormatDictionaryKey(key, keyType), entryValue));
            }
        }

        entries.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));

        var result = new JsonObject();
        foreach (var (key, entryValue) in entries)
        {
            result[key] = SerializeValue(entryValue, valueType, depth + 1, context);
        }

        return result;
    }

    private JsonArray SerializeCollection(
        IEnumerable enumerable,
        Type declaredType,
        Type runtimeType,
        int depth,
        PrototypeSerializationContext context)
    {
        var elementType = PrototypeValueTypeClassifier.GetEnumerableElementType(declaredType)
            ?? PrototypeValueTypeClassifier.GetEnumerableElementType(runtimeType)
            ?? typeof(object);

        IEnumerable items = enumerable;
        if (PrototypeValueTypeClassifier.IsSetType(runtimeType))
        {
            var sorted = enumerable.Cast<object?>().ToList();
            sorted.Sort(static (left, right) =>
                string.CompareOrdinal(PrototypeScalarSerializer.SafeToString(left), PrototypeScalarSerializer.SafeToString(right)));
            items = sorted;
        }

        var result = new JsonArray();
        foreach (var item in items)
            result.Add(SerializeValue(item, elementType, depth + 1, context));

        return result;
    }

    private JsonArray SerializeTuple(
        ITuple tuple,
        Type runtimeType,
        Type declaredType,
        int depth,
        PrototypeSerializationContext context)
    {
        var result = new JsonArray();
        SerializeTupleItems(tuple, runtimeType, declaredType, result, depth, context);
        return result;
    }

    private void SerializeTupleItems(
        ITuple tuple,
        Type runtimeType,
        Type? declaredType,
        JsonArray result,
        int depth,
        PrototypeSerializationContext context)
    {
        var runtimeArgs = PrototypeValueTypeClassifier.GetTupleGenericArguments(runtimeType);
        var declaredArgs = declaredType != null ? PrototypeValueTypeClassifier.GetTupleGenericArguments(declaredType) : Array.Empty<Type>();

        var count = runtimeArgs.Length == 8
            ? Math.Min(7, tuple.Length)
            : Math.Min(runtimeArgs.Length > 0 ? runtimeArgs.Length : tuple.Length, tuple.Length);

        for (var i = 0; i < count; i++)
        {
            var item = tuple[i];
            var itemDeclaredType = i < declaredArgs.Length
                ? declaredArgs[i]
                : i < runtimeArgs.Length
                    ? runtimeArgs[i]
                    : typeof(object);

            result.Add(SerializeValue(item, itemDeclaredType, depth + 1, context));
        }

        if (runtimeArgs.Length != 8)
            return;

        var rest = tuple.Length >= 8 ? tuple[7] : null;
        if (rest is ITuple restTuple && PrototypeValueTypeClassifier.IsTupleType(rest.GetType()))
        {
            var restDeclaredType = declaredArgs.Length == 8 ? declaredArgs[7] : null;
            SerializeTupleItems(restTuple, rest.GetType(), restDeclaredType, result, depth, context);
        }
        else
        {
            result.Add(SerializeValue(rest, typeof(object), depth + 1, context));
        }
    }

    private JsonObject SerializeKeyValuePair(
        object value,
        Type runtimeType,
        int depth,
        PrototypeSerializationContext context)
    {
        var arguments = runtimeType.GetGenericArguments();
        var key = runtimeType.GetProperty("Key")?.GetValue(value);
        var entryValue = runtimeType.GetProperty("Value")?.GetValue(value);

        return new JsonObject
        {
            ["key"] = SerializeValue(key, arguments[0], depth + 1, context),
            ["value"] = SerializeValue(entryValue, arguments[1], depth + 1, context),
        };
    }

    private void WarnUnhandledType(Type runtimeType, Type declaredType)
    {
        if (_warnedFallbackTypes.Add(runtimeType))
            _sawmill.Warning($"Unhandled prototype value type {runtimeType.FullName} (declared as {declaredType.FullName}), writing as empty object");
    }
}
