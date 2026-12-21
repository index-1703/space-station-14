// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Types;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>
/// Serializes scalar values and scalar-like engine types as JSON nodes.
/// </summary>
internal static class PrototypeScalarSerializer
{
    public static JsonNode? TrySerializeScalar(object value, Type runtimeType)
    {
        switch (value)
        {
            case string stringValue:
                return JsonValue.Create(stringValue);

            case bool boolValue:
                return JsonValue.Create(boolValue);

            case char charValue:
                return JsonValue.Create(charValue.ToString());

            case sbyte sbyteValue:
                return JsonValue.Create(sbyteValue);

            case byte byteValue:
                return JsonValue.Create(byteValue);

            case short shortValue:
                return JsonValue.Create(shortValue);

            case ushort ushortValue:
                return JsonValue.Create(ushortValue);

            case int intValue:
                return JsonValue.Create(intValue);

            case uint uintValue:
                return JsonValue.Create(uintValue);

            case long longValue:
                return JsonValue.Create(longValue);

            case ulong ulongValue:
                return JsonValue.Create(ulongValue);

            case decimal decimalValue:
                return JsonValue.Create(decimalValue);

            case float floatValue:
                if (float.IsFinite(floatValue))
                    return JsonValue.Create(floatValue);
                return JsonValue.Create(floatValue.ToString(CultureInfo.InvariantCulture));

            case double doubleValue:
                if (double.IsFinite(doubleValue))
                    return JsonValue.Create(doubleValue);
                return JsonValue.Create(doubleValue.ToString(CultureInfo.InvariantCulture));

            case Enum enumValue:
                return JsonValue.Create(enumValue.ToString());

            case EntityUid entityUid:
                return JsonValue.Create(entityUid.Id);

            case NetEntity netEntity:
                return JsonValue.Create(netEntity.Id);

            case LocId locId:
                return JsonValue.Create(locId.Id);

            case ResPath resPath:
                return JsonValue.Create(resPath.ToString());

            case Color color:
                return JsonValue.Create(color.ToHex());

            case FixedPoint2 fixedPoint:
                return JsonValue.Create(fixedPoint.Float());

            case TimeSpan timeSpan:
                return JsonValue.Create((long) timeSpan.TotalSeconds);

            case DateTime dateTime:
                return JsonValue.Create(dateTime.ToString("O", CultureInfo.InvariantCulture));

            case DateTimeOffset dateTimeOffset:
                return JsonValue.Create(dateTimeOffset.ToString("O", CultureInfo.InvariantCulture));

            case Guid guid:
                return JsonValue.Create(guid.ToString());

            case Angle angle:
                return JsonValue.Create(angle.Degrees);

            case Vector2 vector2:
                return CreateVector(("x", vector2.X), ("y", vector2.Y));

            case Vector2i vector2i:
                return CreateVector(("x", vector2i.X), ("y", vector2i.Y));

            case Vector3 vector3:
                return CreateVector(("x", vector3.X), ("y", vector3.Y), ("z", vector3.Z));

            case Vector4 vector4:
                return CreateVector(("x", vector4.X), ("y", vector4.Y), ("z", vector4.Z), ("w", vector4.W));

            case Box2 box2:
                return new JsonObject
                {
                    ["left"] = JsonValue.Create(box2.Left),
                    ["bottom"] = JsonValue.Create(box2.Bottom),
                    ["right"] = JsonValue.Create(box2.Right),
                    ["top"] = JsonValue.Create(box2.Top),
                };

            case Box2i box2i:
                return new JsonObject
                {
                    ["left"] = JsonValue.Create(box2i.Left),
                    ["bottom"] = JsonValue.Create(box2i.Bottom),
                    ["right"] = JsonValue.Create(box2i.Right),
                    ["top"] = JsonValue.Create(box2i.Top),
                };

            case Regex regex:
                return JsonValue.Create(regex.ToString());
        }

        if (PrototypeValueTypeClassifier.IsProtoIdType(runtimeType))
            return JsonValue.Create(value.ToString() ?? string.Empty);

        if (value is ISelfSerialize selfSerialize)
            return JsonValue.Create(selfSerialize.Serialize());

        return null;
    }

    public static string FormatDictionaryKey(object key, Type keyType)
    {
        switch (key)
        {
            case string stringKey:
                return stringKey;
            case LocId locId:
                return locId.Id;
            case ResPath resPath:
                return resPath.ToString();
            case Color color:
                return color.ToHex();
            case Enum enumKey:
                if (keyType == typeof(Enum) || keyType == typeof(object))
                    return $"{enumKey.GetType().Name}.{enumKey}";
                return enumKey.ToString();
            case EntityUid entityUid:
                return entityUid.Id.ToString(CultureInfo.InvariantCulture);
            case NetEntity netEntity:
                return netEntity.Id.ToString(CultureInfo.InvariantCulture);
            case FixedPoint2 fixedPoint:
                return fixedPoint.Float().ToString(CultureInfo.InvariantCulture);
            case TimeSpan timeSpan:
                return ((long) timeSpan.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        if (PrototypeValueTypeClassifier.IsProtoIdType(key.GetType()))
            return key.ToString() ?? string.Empty;

        return Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public static string SafeToString(object? value)
    {
        try
        {
            return value?.ToString() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static JsonObject CreateVector(params (string Name, object Value)[] components)
    {
        var result = new JsonObject();
        foreach (var (name, componentValue) in components)
            result[name] = CreatePlainNumber(componentValue);
        return result;
    }

    private static JsonNode? CreatePlainNumber(object value)
    {
        switch (value)
        {
            case int intValue:
                return JsonValue.Create(intValue);
            case float floatValue:
                return JsonValue.Create(floatValue);
            case double doubleValue:
                return JsonValue.Create(doubleValue);
            default:
                return JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }
    }
}
