using System.Collections.Concurrent;
using System.Text.Json;
using Gladius.Core.Models;

namespace Gladius.Core.Services;

public sealed class DiagnosticLogService : IDisposable
{
    private const int MaxInMemoryEntries = 5000;
    private const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private const int MaxArchivedFiles = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _logsDir;
    private readonly string _activeLogPath;
    private readonly object _memLock = new();
    private readonly Queue<DiagnosticEntry> _entries = new();
    private readonly BlockingCollection<string> _writeQueue = new(new ConcurrentQueue<string>(), 2048);
    private readonly Thread _writerThread;
    private bool _disposed;

    public DiagnosticLogService(string? logsDir = null)
    {
        _logsDir = logsDir ?? AppInfo.LogsDir;
        _activeLogPath = Path.Combine(_logsDir, "gladius.jsonl");

        _writerThread = new Thread(ProcessWriteQueue)
        {
            IsBackground = true,
            Name = "GladiusDiagnosticLogWriter"
        };
        _writerThread.Start();
    }

    public string LogsDirectory => _logsDir;
    public bool DeepTracingEnabled { get; set; }

    public event Action<DiagnosticEntry>? EntryAdded;

    public void Log(
        LogSeverity severity,
        string category,
        string eventName,
        string message,
        string? outcome = null,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        if (severity == LogSeverity.Trace && !DeepTracingEnabled)
            return;

        DiagnosticEntry entry = new(
            DateTimeOffset.UtcNow,
            severity,
            category,
            eventName,
            message,
            outcome,
            metadata);

        lock (_memLock)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > MaxInMemoryEntries)
                _entries.Dequeue();
        }

        try
        {
            string line = JsonSerializer.Serialize(entry, JsonOptions);
            _writeQueue.TryAdd(line);
        }
        catch
        {
            // Never throw from logging.
        }

        EntryAdded?.Invoke(entry);
    }

    public void Info(string category, string eventName, string message, string? outcome = null, IReadOnlyDictionary<string, string>? metadata = null) =>
        Log(LogSeverity.Info, category, eventName, message, outcome, metadata);

    public void Warn(string category, string eventName, string message, string? outcome = null, IReadOnlyDictionary<string, string>? metadata = null) =>
        Log(LogSeverity.Warn, category, eventName, message, outcome, metadata);

    public void Error(string category, string eventName, string message, string? outcome = null, IReadOnlyDictionary<string, string>? metadata = null) =>
        Log(LogSeverity.Error, category, eventName, message, outcome, metadata);

    public IReadOnlyList<DiagnosticEntry> Snapshot()
    {
        lock (_memLock)
            return _entries.ToArray();
    }

    public IReadOnlyDictionary<LogSeverity, int> GetSeverityCounts()
    {
        Dictionary<LogSeverity, int> counts = Enum.GetValues<LogSeverity>().ToDictionary(s => s, _ => 0);
        lock (_memLock)
        {
            foreach (DiagnosticEntry entry in _entries)
                counts[entry.Severity]++;
        }
        return counts;
    }

    public void ClearInMemory()
    {
        lock (_memLock)
            _entries.Clear();
    }

    public string ExportAsJsonl()
    {
        IReadOnlyList<DiagnosticEntry> snap = Snapshot();
        return string.Join(Environment.NewLine, snap.Select(e => JsonSerializer.Serialize(e, JsonOptions)));
    }

    public void DeleteStoredLogs()
    {
        if (!Directory.Exists(_logsDir))
            return;

        foreach (string file in Directory.EnumerateFiles(_logsDir, "gladius*.jsonl"))
        {
            try { File.Delete(file); }
            catch { /* ignore active lock */ }
        }
    }

    private void ProcessWriteQueue()
    {
        foreach (string line in _writeQueue.GetConsumingEnumerable())
        {
            try
            {
                Directory.CreateDirectory(_logsDir);
                RotateIfNeeded();
                File.AppendAllText(_activeLogPath, line + Environment.NewLine);
            }
            catch
            {
                // Drop disk log line on filesystem error.
            }
        }
    }

    private void RotateIfNeeded()
    {
        FileInfo fi = new(_activeLogPath);
        if (!fi.Exists || fi.Length < MaxFileSizeBytes)
            return;

        for (int i = MaxArchivedFiles; i >= 1; i--)
        {
            string src = i == 1 ? _activeLogPath : Path.Combine(_logsDir, $"gladius.{i - 1}.jsonl");
            string dst = Path.Combine(_logsDir, $"gladius.{i}.jsonl");
            if (File.Exists(src))
                File.Move(src, dst, overwrite: true);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _writeQueue.CompleteAdding();
        _writerThread.Join(TimeSpan.FromSeconds(1));
        _writeQueue.Dispose();
    }
}
