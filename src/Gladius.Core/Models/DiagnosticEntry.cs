using System.Text.Json.Serialization;

namespace Gladius.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LogSeverity
{
    Trace,
    Debug,
    Info,
    Warn,
    Error,
    Fatal
}

public sealed record DiagnosticEntry(
    DateTimeOffset Timestamp,
    LogSeverity Severity,
    string Category,
    string EventName,
    string Message,
    string? Outcome = null,
    IReadOnlyDictionary<string, string>? Metadata = null);
