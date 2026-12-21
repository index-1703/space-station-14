// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System;
using System.Reflection;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Fields;

internal sealed class DataFieldDescriptor
{
    private readonly MemberInfo _member;

    public string Name { get; }
    public Type DeclaredType { get; }
    public bool Include { get; }

    public DataFieldDescriptor(string name, MemberInfo member, Type declaredType, bool include)
    {
        Name = name;
        _member = member;
        DeclaredType = declaredType;
        Include = include;
    }

    public object? GetValue(object instance)
    {
        return _member switch
        {
            FieldInfo field => field.GetValue(instance),
            PropertyInfo property => property.GetValue(instance),
            _ => null,
        };
    }
}
