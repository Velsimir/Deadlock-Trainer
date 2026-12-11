using System.Globalization;

namespace DeadlockTrainer;

public sealed class ProbeLog
{
    const int MaxLines = 20000;

    readonly object _gate = new();
    readonly string _path;
    readonly SortedDictionary<string, int> _counts = new(StringComparer.Ordinal);
    StreamWriter? _writer;
    int _lines;

    public ProbeLog(string path)
    {
        _path = path;
    }

    public bool Enabled
    {
        get { lock (_gate) return _writer != null; }
    }

    public string FilePath => _path;

    public void Start()
    {
        lock (_gate)
        {
            if (_writer != null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            _writer = new StreamWriter(_path, append: true) { AutoFlush = true };
            _counts.Clear();
            _lines = 0;
            WriteRaw("SESSION", "start");
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_writer == null) return;
            foreach (var pair in _counts)
                WriteRaw("COUNT", $"{pair.Value,6}  {pair.Key}");
            WriteRaw("SESSION", "stop");
            _writer.Dispose();
            _writer = null;
        }
    }

    public void Line(string category, string text)
    {
        lock (_gate)
        {
            if (_writer == null || _lines >= MaxLines) return;
            _lines++;
            WriteRaw(category, text);
        }
    }

    public void Count(string key)
    {
        lock (_gate)
        {
            if (_writer == null) return;
            _counts[key] = _counts.GetValueOrDefault(key) + 1;
        }
    }

    void WriteRaw(string category, string text)
    {
        _writer!.WriteLine($"{DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} {category,-9} {text}");
    }
}
