// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Collections.Generic;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;

/// <summary>
/// Tracks objects currently being serialized to prevent reference cycles.
/// </summary>
internal sealed class PrototypeSerializationContext
{
    private readonly HashSet<object> _stack = new(ReferenceEqualityComparer.Instance);

    public PrototypeSerializationContext(PrototypeSerializationOptions options)
    {
        Options = options;
    }

    public PrototypeSerializationOptions Options { get; }

    public bool TryEnter(object value)
    {
        return _stack.Add(value);
    }

    public void Exit(object value)
    {
        _stack.Remove(value);
    }
}
