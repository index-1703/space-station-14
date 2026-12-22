// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Robust.Shared.Log;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport;

/// <summary>Writes one ID-indexed JSON file per server prototype kind.</summary>
public static class PrototypeJsonExporter
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Overwrites files directly and returns false if any kind could not be exported in full.</summary>
    public static bool ExportAll(IPrototypeManager prototypes, ISerializationManager serialization, string outputDirectory, ISawmill log)
    {
        var timer = Stopwatch.StartNew();
        var context = new ExportContext(log);
        var builder = new PrototypeJsonBuilder(prototypes, serialization, context);
        var files = 0;
        var total = 0;
        Type[] types;

        try
        {
            Directory.CreateDirectory(outputDirectory);
            types = prototypes.EnumeratePrototypeKinds().OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();
            log.Info($"Exporting wiki prototypes to {outputDirectory}");

            foreach (var group in types.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Count() > 1)
                {
                    log.Error($"Conflicting prototype file names: {string.Join(", ", group.Select(t => t.FullName))}");
                    continue;
                }

                var kind = group.First();
                var path = Path.Combine(outputDirectory, kind.Name + ".json");
                try
                {
                    var instances = prototypes.EnumeratePrototypes(kind)
                        .Where(p => p is not IInheritingPrototype { Abstract: true })
                        .OrderBy(p => p.ID, StringComparer.Ordinal).ToArray();
                    if (!WritePrototypeKindFile(path, instances, builder, context))
                    {
                        log.Error($"{kind.Name}.json is incomplete due to serialization errors");
                        continue;
                    }

                    files++;
                    total += instances.Length;
                }
                catch (Exception e)
                {
                    log.Error($"Could not export {path}: {e.GetBaseException().Message}");
                }
            }
        }
        catch (Exception e)
        {
            log.Error($"Wiki export incomplete ({outputDirectory}): {e.GetBaseException().Message}");
            return false;
        }

        var complete = files == types.Length;
        var summary = $"Wiki export {(complete ? "finished" : "INCOMPLETE")}: {total} prototypes, " +
                      $"{files}/{types.Length} files in {timer.Elapsed.TotalSeconds:F2}s";
        if (complete)
            log.Info(summary);
        else
            log.Error(summary);

        return complete;
    }

    private static bool WritePrototypeKindFile(string path, IPrototype[] instances, PrototypeJsonBuilder builder,
        ExportContext context)
    {
        context.BeginKind();
        using var stream = File.Create(path);
        using var writer = new Utf8JsonWriter(stream, WriterOptions);

        writer.WriteStartObject();
        foreach (var prototype in instances)
        {
            var result = builder.BuildPrototype(prototype);
            if (result == null)
                continue;

            writer.WritePropertyName(prototype.ID);
            result.WriteTo(writer);
            writer.Flush();
        }

        writer.WriteEndObject();
        return !context.KindFailed;
    }
}
