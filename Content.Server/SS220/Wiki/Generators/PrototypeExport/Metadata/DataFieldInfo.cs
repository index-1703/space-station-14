// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Reflection;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Metadata;

/// <summary>A field or property and its serialization rules.</summary>
internal sealed record DataFieldInfo(string Name, Type DeclaredType, MemberInfo Member, DataFieldBaseAttribute Attribute)
{
    public bool Include => Attribute is IncludeDataFieldAttribute;

    public object? GetValue(object instance)
    {
        return Member switch
        {
            FieldInfo field => field.GetValue(instance),
            PropertyInfo property => property.GetValue(instance),
            _ => throw new InvalidOperationException($"Unsupported data member: {Member}"),
        };
    }
}
