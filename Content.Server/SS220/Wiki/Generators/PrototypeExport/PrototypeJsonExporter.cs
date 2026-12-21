// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport;

/// <summary>
/// Exports every registered prototype kind as a JSON object file keyed by prototype ID.
/// One file contains all non-abstract prototypes of one kind.
/// </summary>
public static class PrototypeJsonExporter
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void ExportAll(IPrototypeManager prototypeManager, string outputDirectory, ISawmill sawmill)
    {
        Directory.CreateDirectory(outputDirectory);

        var serializer = new PrototypeJsonSerializer(sawmill);
        var kinds = prototypeManager
            .EnumeratePrototypeKinds()
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToList();

        var totalPrototypes = 0;

        foreach (var kind in kinds)
        {
            var filePath = Path.Combine(outputDirectory, kind.Name + ".json");
            var count = 0;

            using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var writer = new Utf8JsonWriter(stream, WriterOptions);

            writer.WriteStartObject();

            var prototypes = prototypeManager
                .EnumeratePrototypes(kind)
                .Where(prototype => prototype is not IInheritingPrototype { Abstract: true })
                .OrderBy(prototype => prototype.ID, StringComparer.Ordinal);

            foreach (var prototype in prototypes)
            {
                writer.WritePropertyName(prototype.ID);
                serializer.SerializePrototype(prototype).WriteTo(writer);
                count++;
            }

            writer.WriteEndObject();
            writer.Flush();

            totalPrototypes += count;
            sawmill.Info($"Written {filePath} ({count} prototypes)");
        }

        sawmill.Info($"Wiki prototype export finished: {kinds.Count} files, {totalPrototypes} prototypes, directory={outputDirectory}");
    }
}
