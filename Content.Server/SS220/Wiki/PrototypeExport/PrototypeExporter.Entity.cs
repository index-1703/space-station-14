// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Text.Json.Nodes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Server.SS220.Wiki.PrototypeExport;

internal sealed partial class PrototypeExporter
{
    /// <summary>
    /// Logs the failed component together with its prototype ID without interrupting the export.
    /// </summary>
    private void LogComponentError(string prototypeId, string componentName, Exception exception)
    {
        _log.Log(LogLevel.Error, exception, "Failed to export component {Component} of entity {Id}; writing null",
            componentName, prototypeId);
    }

    /// <summary>
    /// Registers a component writer scoped to this entity prototype without changing nested registry serialization.
    /// </summary>
    private void ConfigureEntitySerialization(EntityPrototype prototype, ISerializationContext context)
    {
        context.SerializerProvider.RegisterSerializer(new EntityComponentWriter(this, prototype));
    }

    /// <summary>
    /// Inserts captured components, localized text and resolved category IDs into the entity JSON.
    /// Restores ordinal property order after adding fields so the exported format remains stable.
    /// </summary>
    private void CustomizeEntityData(EntityPrototype prototype, JsonObject data, ISerializationContext context)
    {
        if (!context.SerializerProvider.TryGetTypeSerializer<ITypeWriter<ComponentRegistry>, ComponentRegistry>(out var writer)
            || writer is not EntityComponentWriter componentWriter)
        {
            throw new InvalidOperationException("Entity prototype customization requires its component writer.");
        }

        data["components"] = componentWriter.Components;
        SetCustomField(prototype, data, "localizedName", JsonValue.Create(prototype.Name));
        SetCustomField(prototype, data, "localizedDescription", JsonValue.Create(prototype.Description));
        SetCustomField(prototype, data, "localizedSuffix", JsonValue.Create(prototype.EditorSuffix));
        SetCustomField(prototype, data, "resolvedCategories", new JsonArray(prototype.Categories
            .Select(category => category.ID)
            .Order(StringComparer.Ordinal)
            .Select(category => (JsonNode?) JsonValue.Create(category))
            .ToArray()));

        var properties = data.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
        data.Clear();
        foreach (var (key, value) in properties)
        {
            data.Add(key, value);
        }
    }

    /// <summary>
    /// Captures component JSON for one entity prototype while retaining Robust's format for nested registries.
    /// </summary>
    private sealed class EntityComponentWriter : ITypeWriter<ComponentRegistry>
    {
        private readonly PrototypeExporter _exporter;
        private readonly EntityPrototype _entityPrototype;
        private readonly ComponentRegistrySerializer _registrySerializer = new();

        public JsonObject Components { get; } = new();

        /// <summary>
        /// Binds the writer to one prototype and the exporter that records component failures.
        /// </summary>
        public EntityComponentWriter(PrototypeExporter exporter, EntityPrototype entityPrototype)
        {
            _exporter = exporter;
            _entityPrototype = entityPrototype;
        }

        /// <summary>
        /// Captures the prototype's components in name order and returns a placeholder for later JSON replacement.
        /// Delegates nested component registries to Robust's standard sequence serializer.
        /// </summary>
        public DataNode Write(ISerializationManager serializationManager, ComponentRegistry value,
            IDependencyCollection dependencies, bool alwaysWrite, ISerializationContext? context)
        {
            // Nested registries keep Robust's sequence format.
            if (!ReferenceEquals(value, _entityPrototype.Components))
                return _registrySerializer.Write(serializationManager, value, dependencies, alwaysWrite, context);

            foreach (var (componentName, entry) in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                Components.Add(componentName,
                    SerializeComponent(serializationManager, componentName, entry, alwaysWrite, context));
            }

            // Components are already converted independently and replace this placeholder after ToJson.
            return new MappingDataNode();
        }

        /// <summary>
        /// Serializes and converts one component to JSON; logs failures and returns null so other components continue.
        /// </summary>
        private JsonNode? SerializeComponent(ISerializationManager serializationManager, string componentName,
            EntityPrototype.ComponentRegistryEntry entry, bool alwaysWrite, ISerializationContext? context)
        {
            try
            {
                var node = serializationManager.WriteValueAs<MappingDataNode>(entry.Component, alwaysWrite, context);
                return ToJson(node);
            }
            catch (Exception e)
            {
                _exporter.LogComponentError(_entityPrototype.ID, componentName, e);
                return null;
            }
        }
    }
}
