// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.Manager.Definition;
using Robust.Shared.Utility;
using YamlDotNet.Serialization.NamingConventions;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Metadata;

/// <summary>
/// Mirrors DataDefinition's member selection using public engine helpers. BaseFieldDefinitions
/// is internal, and WriteValue omits read-only fields even when alwaysWrite is enabled.
/// </summary>
internal sealed class DataFieldInspector
{
    private readonly Dictionary<Type, (IReadOnlyList<DataFieldInfo> Fields, bool HasExcludedFields)> _definitions = new();

    /// <summary>Share field descriptions across instances for the lifetime of one export.</summary>
    public (IReadOnlyList<DataFieldInfo> Fields, bool HasExcludedFields) Inspect(Type type)
    {
        if (_definitions.TryGetValue(type, out var definition))
            return definition;

        var record = IsDataRecord(type);
        var fields = new List<DataFieldInfo>();
        var excluded = false;
        foreach (var (member, backing) in GetMembers(type))
        {
            var field = GetDataField(member, backing, record);
            if (field == null)
                continue;

            // Never let WriteValue restore skipped fields when every member was excluded.
            if (IsExcludedMember(member) || (backing != null && IsExcludedMember(backing)) || IsService(field.DeclaredType))
                excluded = true;
            else
                fields.Add(field);
        }

        // EmitSerializeDelegate iterates the priority-sorted definitions backwards, first tag wins.
        fields.Sort((a, b) => b.Attribute.Priority.CompareTo(a.Attribute.Priority));
        fields.Reverse();
        _definitions.Add(type, (fields, excluded));
        return (fields, excluded);
    }

    private static bool IsDataRecord(Type type)
    {
        return type.GetCustomAttributesData().Any(a => a.AttributeType.IsDefined(typeof(MeansDataRecordAttribute))) ||
               type.GetInterfaces().Append(type).Any(t => t.IsDefined(typeof(ImplicitDataRecordAttribute), true));
    }

    public static bool IsDataDefinition(Type type)
    {
        return IsDataRecord(type) ||
               type.GetCustomAttributesData().Any(a => a.AttributeType.IsDefined(typeof(MeansDataDefinitionAttribute))) ||
               type.GetInterfaces().Append(type).Any(t => t.IsDefined(typeof(ImplicitDataDefinitionForInheritorsAttribute), true));
    }

    private static IEnumerable<(MemberInfo Member, FieldInfo? Backing)> GetMembers(Type type)
    {
        foreach (var field in type.GetAllFields())
        {
            if (!field.IsBackingField())
                yield return (field, null);
        }

        // GetAllProperties visits derived types first. Keep the most specific override.
        var getters = new HashSet<MethodInfo>();
        foreach (var property in type.GetAllProperties())
        {
            if (property.GetMethod == null || property.GetIndexParameters().Length != 0 ||
                !getters.Add(property.GetMethod.GetBaseDefinition()))
                continue;

            var backing = property.DeclaringType?.GetField($"<{property.Name}>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic);
            yield return (property, backing);
        }
    }

    private static DataFieldInfo? GetDataField(MemberInfo member, FieldInfo? backing, bool record)
    {
        var attribute = member.GetCustomAttribute<DataFieldBaseAttribute>(true) ??
                        backing?.GetCustomAttribute<DataFieldBaseAttribute>();
        if (attribute == null)
        {
            // Records implicitly include regular fields and auto-properties only.
            if (!record || (member is PropertyInfo && backing == null))
                return null;

            if (member is FieldInfo && member.IsDefined(typeof(CompilerGeneratedAttribute)))
                return null;

            attribute = new DataFieldAttribute(CamelCaseNamingConvention.Instance.Apply(member.Name));
        }

        var fieldType = member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;
        var name = (attribute as DataFieldAttribute)?.Tag ?? DataDefinitionUtility.AutoGenerateTag(member.Name);
        return new DataFieldInfo(name, fieldType, member, attribute);
    }

    private static bool IsExcludedMember(MemberInfo member)
    {
        return member.IsDefined(typeof(NonSerializedAttribute), true) || member.IsDefined(typeof(DependencyAttribute), true);
    }

    public static bool IsService(Type type)
    {
        return type.IsAssignableTo(typeof(Delegate)) || type.IsAssignableTo(typeof(MemberInfo)) ||
               type.IsAssignableTo(typeof(Stream)) || type.IsAssignableTo(typeof(Task)) ||
               type.IsAssignableTo(typeof(IEntityManager)) || type.IsAssignableTo(typeof(EntitySystem)) ||
               type.IsAssignableTo(typeof(IPrototypeManager)) || type.IsAssignableTo(typeof(ISerializationManager)) ||
               type.IsAssignableTo(typeof(ILocalizationManager)) || type.IsAssignableTo(typeof(ISawmill)) ||
               type.IsAssignableTo(typeof(ILogManager));
    }
}
