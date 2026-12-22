// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using Robust.Shared.Log;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport;

/// <summary>Tracks recursion and reports each distinct diagnostic once per export.</summary>
internal sealed class ExportContext(ISawmill log)
{
    public const int MaxDepth = 64;

    private readonly HashSet<object> _active = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _path = new();
    private readonly HashSet<(Type Type, string Reason, bool Warning)> _reported = new();

    public bool KindFailed { get; private set; }
    public int Depth => _path.Count - 1;

    public void BeginKind()
    {
        KindFailed = false;
    }

    public bool TryEnterValue(string segment, Type declared, object value)
    {
        if (!value.GetType().IsValueType && !_active.Add(value))
        {
            ReportError("Reference cycle", declared, value, suffix: segment);
            return false;
        }

        _path.Add(segment);
        return true;
    }

    public void ExitValue(object value)
    {
        if (!value.GetType().IsValueType)
            _active.Remove(value);

        _path.RemoveAt(_path.Count - 1);
    }

    public void ReportError(string reason, Type declared, object? value, Exception? exception = null, string suffix = "")
    {
        KindFailed = true;
        if (!_reported.Add((value?.GetType() ?? declared, reason, false)))
            return;

        log.Error($"{string.Concat(_path)}{suffix}: {reason} " +
                  $"(declared: {declared.Name}, runtime: {value?.GetType().Name ?? "unknown"}){ExceptionMessage(exception)}");
    }

    public void ReportWarning(string reason, Type type, Exception? exception = null, string suffix = "")
    {
        if (_reported.Add((type, reason, true)))
            log.Warning($"{string.Concat(_path)}{suffix}: {reason}{ExceptionMessage(exception)}");
    }

    private static string ExceptionMessage(Exception? exception)
    {
        return exception == null ? string.Empty : $": {exception.GetBaseException().Message}";
    }
}
