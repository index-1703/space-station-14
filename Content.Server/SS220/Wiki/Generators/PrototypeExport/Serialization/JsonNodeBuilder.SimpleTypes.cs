// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

internal sealed partial class JsonNodeBuilder
{
    /// <summary>Preserves CLR number types, using seconds, degrees, and RGBA for game units.</summary>
    private static bool TryBuildSimpleValue(object value, out JsonNode? result)
    {
        result = value switch
        {
            string text => JsonValue.Create(text),
            char c => JsonValue.Create(c.ToString()),
            bool b => JsonValue.Create(b),
            byte n => JsonValue.Create(n),
            sbyte n => JsonValue.Create(n),
            short n => JsonValue.Create(n),
            ushort n => JsonValue.Create(n),
            int n => JsonValue.Create(n),
            uint n => JsonValue.Create(n),
            long n => JsonValue.Create(n),
            ulong n => JsonValue.Create(n),
            decimal n => JsonValue.Create(n),
            float n => Number(n),
            double n => Number(n),
            Enum e => JsonValue.Create(e.ToString()),
            EntityUid uid => JsonValue.Create(uid.Id),
            NetEntity net => JsonValue.Create(net.Id),
            LocId loc => JsonValue.Create(loc.Id ?? string.Empty),
            ResPath path => JsonValue.Create(path.ToString() ?? string.Empty),
            Color color => JsonValue.Create(color.ToHex()),
            FixedPoint2 amount => JsonValue.Create(amount.Value / 100m),
            FixedPoint4 amount => JsonValue.Create(amount.Value / 10000m),
            TimeSpan duration => JsonValue.Create(duration.Ticks / (decimal) TimeSpan.TicksPerSecond),
            DateTime date => JsonValue.Create(date.ToString("O", CultureInfo.InvariantCulture)),
            DateTimeOffset date => JsonValue.Create(date.ToString("O", CultureInfo.InvariantCulture)),
            Guid id => JsonValue.Create(id),
            Angle angle => Number(angle.Degrees),
            Vector2 v => new JsonObject { ["x"] = Number(v.X), ["y"] = Number(v.Y) },
            Vector2i v => new JsonObject { ["x"] = v.X, ["y"] = v.Y },
            Vector3 v => new JsonObject { ["x"] = Number(v.X), ["y"] = Number(v.Y), ["z"] = Number(v.Z) },
            Vector4 v => new JsonObject { ["x"] = Number(v.X), ["y"] = Number(v.Y), ["z"] = Number(v.Z), ["w"] = Number(v.W) },
            Box2 b => new JsonObject { ["left"] = Number(b.Left), ["bottom"] = Number(b.Bottom), ["right"] = Number(b.Right), ["top"] = Number(b.Top) },
            Box2i b => new JsonObject { ["left"] = b.Left, ["bottom"] = b.Bottom, ["right"] = b.Right, ["top"] = b.Top },
            Regex regex => new JsonObject { ["pattern"] = regex.ToString(), ["options"] = regex.Options.ToString() },
            _ when IsProtoIdType(value.GetType()) => JsonValue.Create(value.ToString()),
            _ => null,
        };

        return result != null;
    }

    private static bool IsProtoIdType(Type type)
    {
        if (!type.IsGenericType)
            return type == typeof(EntProtoId);

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(ProtoId<>) || definition == typeof(EntProtoId<>);
    }

    private static JsonValue Number(float value)
    {
        return float.IsFinite(value) ? JsonValue.Create(value) : JsonValue.Create(value.ToString(CultureInfo.InvariantCulture));
    }

    private static JsonValue Number(double value)
    {
        return double.IsFinite(value) ? JsonValue.Create(value) : JsonValue.Create(value.ToString(CultureInfo.InvariantCulture));
    }
}
