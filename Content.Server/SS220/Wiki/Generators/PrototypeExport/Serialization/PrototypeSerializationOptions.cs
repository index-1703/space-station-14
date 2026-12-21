// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>
/// Configures prototype JSON serialization.
/// </summary>
internal sealed class PrototypeSerializationOptions
{
    public static PrototypeSerializationOptions Default { get; } = new();

    public int MaxDepth { get; init; } = 32;
    public string IdPropertyName { get; init; } = "id";
    public string TypeTagPrefix { get; init; } = "!type:";
}
