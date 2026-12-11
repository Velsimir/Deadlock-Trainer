namespace DeadlockTrainer;

public sealed class FileLog
{
    readonly object _gate = new();
    readonly string _path;

    public FileLog(string path)
    {
        _path = path;
    }

    public void Line(string text)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
            }
            catch (IOException)
            {
            }
        }
    }
}
