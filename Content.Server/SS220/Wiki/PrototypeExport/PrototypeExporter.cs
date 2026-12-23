// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server.SS220.Wiki.PrototypeExport;

/// <summary>
/// Exports loaded server instances. Robust omits readOnly data fields even with alwaysWrite,
/// and components ignored by the server are absent from the component registry.
/// </summary>
internal sealed partial class PrototypeExporter
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IResourceManager _resources = default!;

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic),
        Indented = true,
    };

    private const int FlushThreshold = 64 * 1024;
    private readonly ISawmill _log = Logger.GetSawmill("prototype.export");

    /// <summary>
    /// Injects the services required to serialize prototypes and write JSON files.
    /// </summary>
    public PrototypeExporter(IDependencyCollection dependencies)
    {
        dependencies.InjectDependencies(this);
    }

    /// <summary>
    /// Exports loaded non-abstract server prototypes as JSON files grouped by prototype kind.
    /// Failures are logged; partially written results may remain in the output directory.
    /// </summary>
    /// <param name="outputRoot">
    /// Shared physical output root; an empty value uses UserData. Relative paths use the process working directory.
    /// This exporter appends the prototypes subdirectory.
    /// </param>
    public void Export(string outputRoot)
    {
        try
        {
            if (string.IsNullOrEmpty(outputRoot))
                outputRoot = _resources.UserData.RootDir
                    ?? throw new InvalidOperationException("The UserData physical directory is unavailable; specify an export output path.");

            var outputDirectory = Path.Combine(Path.GetFullPath(outputRoot), "prototypes");
            Directory.CreateDirectory(outputDirectory);

            // Transform.parent needs an EntityUid writer. Prototypes have no live entities to include.
            var entitySerializer = new EntitySerializer(_systems.DependencyCollection,
                new SerializationOptions { MissingEntityBehaviour = MissingEntityBehaviour.Ignore });

            foreach (var kind in _prototypes.GetPrototypeKinds().Order(StringComparer.Ordinal))
            {
                try
                {
                    ExportPrototypeKind(kind, entitySerializer, outputDirectory);
                }
                catch (Exception e)
                {
                    _log.Log(LogLevel.Error, e, "Failed to export prototype kind {Kind}", kind);
                }
            }
        }
        catch (Exception e)
        {
            _log.Log(LogLevel.Error, e, "Failed to export prototypes under {Directory}", outputRoot);
        }
    }

    /// <summary>
    /// Writes non-abstract prototypes of one kind in ID order, continuing after prototype serialization errors.
    /// Creates the output file only when the first prototype is ready to be written.
    /// </summary>
    private void ExportPrototypeKind(string kind, EntitySerializer entitySerializer, string outputDirectory)
    {
        var prototypeType = _prototypes.GetKindType(kind);
        var prototypes = _prototypes.EnumeratePrototypes(prototypeType).OrderBy(p => p.ID, StringComparer.Ordinal);
        Stream? stream = null;
        Utf8JsonWriter? writer = null;
        try
        {
            foreach (var prototype in prototypes)
            {
                if (prototype is IInheritingPrototype { Abstract: true })
                    continue;

                if (!TrySerializePrototype(kind, prototypeType, prototype, entitySerializer, out var data))
                    continue;

                // Create the file only once there is a prototype to write.
                if (writer == null)
                {
                    stream = File.Open(Path.Combine(outputDirectory, $"{kind}.json"),
                        FileMode.Create, FileAccess.Write, FileShare.None);
                    writer = new Utf8JsonWriter(stream, WriterOptions);
                    writer.WriteStartObject();
                }

                writer.WritePropertyName(prototype.ID);
                if (data == null)
                    writer.WriteNullValue();
                else
                    data.WriteTo(writer);

                if (writer.BytesPending >= FlushThreshold)
                    writer.Flush();
            }

            writer?.WriteEndObject();
        }
        finally
        {
            using (stream)
            {
                writer?.Dispose();
            }
        }
    }

    /// <summary>
    /// Serializes one prototype using an isolated context and applies type-specific JSON customization.
    /// Logs prototype-level failures and returns false without preventing subsequent prototypes from being exported.
    /// </summary>
    private bool TrySerializePrototype(string kind, Type prototypeType, IPrototype prototype, EntitySerializer entitySerializer,
        out JsonNode? data)
    {
        try
        {
            var context = new EntityDiffContext();
            context.SerializerProvider.RegisterSerializer(entitySerializer);
            ConfigurePrototypeSerialization(prototype, context);

            var node = _serialization.WriteValue(prototypeType, prototype, alwaysWrite: true, context: context);
            data = ToJson(node);
            CustomizePrototypeData(prototype, data, context);

            return true;
        }
        catch (Exception e)
        {
            _log.Log(LogLevel.Error, e, "Failed to export {Kind} prototype {Id}", kind, prototype.ID);
            data = null;
            return false;
        }
    }

    /// <summary>
    /// Recursively converts serialization nodes to JSON, preserving scalar strings, nulls and polymorphic type tags.
    /// </summary>
    private static JsonNode? ToJson(DataNode node)
    {
        JsonNode? value = node switch
        {
            { IsNull: true } => null,
            ValueDataNode scalar => JsonValue.Create(scalar.Value),
            SequenceDataNode sequence => new JsonArray(sequence.Select(ToJson).ToArray()),
            MappingDataNode mapping => ToJsonObject(mapping),
            _ => throw new NotSupportedException($"Unsupported data node: {node.GetType()}"),
        };

        if (node.Tag is { } tag && tag.StartsWith("!type:", StringComparison.Ordinal))
            return new JsonObject { [tag] = value };

        return value;
    }

    /// <summary>
    /// Converts a mapping to a JSON object with keys sorted using ordinal comparison.
    /// </summary>
    private static JsonObject ToJsonObject(MappingDataNode mapping)
    {
        var result = new JsonObject();
        foreach (var (key, child) in mapping.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            result.Add(key, ToJson(child));
        }

        return result;
    }
}
