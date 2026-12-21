// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.Manager.Definition;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Fields;

/// <summary>
/// Discovers and caches serializable data definition members through reflection.
/// </summary>
internal sealed class PrototypeDataFieldInspector
{
    private readonly Dictionary<Type, DataFieldDescriptor[]> _dataFieldCache = new();
    private readonly Dictionary<Type, bool> _dataDefinitionCache = new();
    private readonly Dictionary<Type, bool> _dataRecordCache = new();

    public DataFieldDescriptor[] GetDataFields(Type type)
    {
        if (_dataFieldCache.TryGetValue(type, out var cached))
            return cached;

        var fields = new List<DataFieldDescriptor>();
        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        var hierarchy = new Stack<Type>();
        var isDataRecord = IsDataRecordType(type);

        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
            hierarchy.Push(current);

        while (hierarchy.Count > 0)
        {
            var current = hierarchy.Pop();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            foreach (var member in current.GetMembers(flags))
            {
                Type memberType;

                switch (member)
                {
                    case FieldInfo fieldInfo:
                        if (fieldInfo.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                            continue;
                        memberType = fieldInfo.FieldType;
                        break;

                    case PropertyInfo propertyInfo:
                        if (!propertyInfo.CanRead || propertyInfo.GetIndexParameters().Length > 0)
                            continue;
                        memberType = propertyInfo.PropertyType;
                        break;

                    default:
                        continue;
                }

                if (member.Name.StartsWith('<'))
                    continue;

                if (member.GetCustomAttribute<NonSerializedAttribute>(inherit: true) != null)
                    continue;

                var include = member.GetCustomAttribute<IncludeDataFieldAttribute>(inherit: true);
                DataFieldAttribute? dataField = null;

                if (include == null)
                {
                    dataField = member.GetCustomAttribute<DataFieldAttribute>(inherit: true);

                    if (dataField == null)
                    {
                        if (!isDataRecord)
                            continue;

                        if (member is PropertyInfo recordProperty)
                        {
                            if (!HasAutoPropertyBackingField(recordProperty.DeclaringType!, recordProperty.Name))
                                continue;
                        }

                        var recordName = DataDefinitionUtility.AutoGenerateTag(member.Name.TrimStart('_'));
                        AddOrReplaceField(
                            fields,
                            indexes,
                            new DataFieldDescriptor(
                                recordName,
                                member,
                                memberType,
                                include: false));
                        continue;
                    }
                }

                if (include != null)
                {
                    fields.Add(new DataFieldDescriptor(string.Empty, member, memberType, include: true));
                    continue;
                }

                var name = dataField!.Tag ?? DataDefinitionUtility.AutoGenerateTag(member.Name);
                AddOrReplaceField(
                    fields,
                    indexes,
                    new DataFieldDescriptor(
                        name,
                        member,
                        memberType,
                        include: false));
            }
        }

        var result = fields.ToArray();
        _dataFieldCache[type] = result;
        return result;
    }

    public bool IsDataDefinitionType(Type type)
    {
        if (_dataDefinitionCache.TryGetValue(type, out var cached))
            return cached;

        var result = type.GetCustomAttribute<DataDefinitionAttribute>(inherit: true) != null ||
                     IsDataRecordType(type);

        if (!result)
        {
            for (var current = type; current != null && !result; current = current.BaseType)
            {
                result = current.GetCustomAttribute<ImplicitDataDefinitionForInheritorsAttribute>(inherit: false) != null ||
                         current.GetCustomAttribute<ImplicitDataRecordAttribute>(inherit: false) != null;
            }
        }

        if (!result)
        {
            foreach (var iface in type.GetInterfaces())
            {
                if (iface.GetCustomAttribute<ImplicitDataDefinitionForInheritorsAttribute>(inherit: false) != null ||
                    iface.GetCustomAttribute<ImplicitDataRecordAttribute>(inherit: false) != null)
                {
                    result = true;
                    break;
                }
            }
        }

        _dataDefinitionCache[type] = result;
        return result;
    }

    private static void AddOrReplaceField(
        List<DataFieldDescriptor> fields,
        Dictionary<string, int> indexes,
        DataFieldDescriptor descriptor)
    {
        if (indexes.TryGetValue(descriptor.Name, out var index))
        {
            fields[index] = descriptor;
        }
        else
        {
            indexes[descriptor.Name] = fields.Count;
            fields.Add(descriptor);
        }
    }

    private static bool HasAutoPropertyBackingField(Type declaringType, string propertyName)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        return declaringType.GetField($"<{propertyName}>k__BackingField", flags) != null;
    }

    private bool IsDataRecordType(Type type)
    {
        if (_dataRecordCache.TryGetValue(type, out var cached))
            return cached;

        var result = type.GetCustomAttribute<DataRecordAttribute>(inherit: false) != null ||
                     type.GetCustomAttribute<ImplicitDataRecordAttribute>(inherit: true) != null;

        if (!result)
        {
            foreach (var iface in type.GetInterfaces())
            {
                if (iface.GetCustomAttribute<ImplicitDataRecordAttribute>(inherit: false) != null)
                {
                    result = true;
                    break;
                }
            }
        }

        _dataRecordCache[type] = result;
        return result;
    }
}
