// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System;
using System.Collections;
using System.Collections.Generic;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Types;

/// <summary>
/// Classifies runtime and declared value types without inspecting values.
/// </summary>
internal static class PrototypeValueTypeClassifier
{
    public static bool IsProtoIdType(Type type)
    {
        if (type == typeof(EntProtoId))
            return true;

        if (!type.IsGenericType)
            return false;

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(ProtoId<>) || definition == typeof(EntProtoId<>);
    }

    public static bool IsTupleType(Type type)
    {
        if (!type.IsGenericType)
            return false;

        var definition = type.GetGenericTypeDefinition();
        var fullName = definition.FullName;
        return fullName != null &&
               (fullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal) ||
                fullName.StartsWith("System.Tuple`", StringComparison.Ordinal));
    }

    public static Type[] GetTupleGenericArguments(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return IsTupleType(underlying) ? underlying.GetGenericArguments() : Array.Empty<Type>();
    }

    public static bool TryGetDictionaryTypes(Type type, out Type keyType, out Type valueType)
    {
        var dictionaryInterface = GetGenericInterface(type, typeof(IDictionary<,>))
            ?? GetGenericInterface(type, typeof(IReadOnlyDictionary<,>));

        if (dictionaryInterface != null)
        {
            var arguments = dictionaryInterface.GetGenericArguments();
            keyType = arguments[0];
            valueType = arguments[1];
            return true;
        }

        // Custom read-only dictionary-like collections (e.g. TtsVoicePreferences) enumerate KeyValuePair items.
        // Regular list/set/array collections are intentionally excluded and stay JSON arrays.
        if (!IsCollectionType(type))
        {
            var enumerableInterface = GetGenericInterface(type, typeof(IEnumerable<>));
            var elementType = enumerableInterface?.GetGenericArguments()[0];
            if (elementType != null &&
                elementType.IsGenericType &&
                elementType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            {
                var arguments = elementType.GetGenericArguments();
                keyType = arguments[0];
                valueType = arguments[1];
                return true;
            }
        }

        keyType = typeof(object);
        valueType = typeof(object);
        return false;
    }

    public static bool IsCollectionType(Type type)
    {
        if (type.IsArray)
            return true;

        return typeof(ICollection).IsAssignableFrom(type) ||
               GetGenericInterface(type, typeof(ICollection<>)) != null ||
               GetGenericInterface(type, typeof(IReadOnlyCollection<>)) != null;
    }

    public static Type? GetEnumerableElementType(Type type)
    {
        if (type.IsArray)
            return type.GetElementType();

        return GetGenericInterface(type, typeof(IEnumerable<>))?.GetGenericArguments()[0];
    }

    public static bool IsSetType(Type type)
    {
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (definition == typeof(HashSet<>) || definition == typeof(ISet<>) || definition == typeof(IReadOnlySet<>))
                return true;
        }

        return GetGenericInterface(type, typeof(ISet<>)) != null ||
               GetGenericInterface(type, typeof(IReadOnlySet<>)) != null;
    }

    private static Type? GetGenericInterface(Type type, Type genericDefinition)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == genericDefinition)
            return type;

        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && iface.GetGenericTypeDefinition() == genericDefinition)
                return iface;
        }

        return null;
    }
}
