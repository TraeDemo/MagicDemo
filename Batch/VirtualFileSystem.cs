using Magic.Demo.Core;

namespace Magic.Demo.Batch;

/// <summary>Rooted, case-insensitive in-memory projection of the deployment source tree.</summary>
public sealed class VirtualFileSystem
{
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> dataFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();

    public event EventHandler<VfsChangedEventArgs>? Changed;

    public static string NormalizePath(string path)
    {
        path = path.Replace('\\', '/').Trim();
        while (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        var parts = new List<string>();
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..")
            {
                if (parts.Count > 0 && parts[^1] != "..") parts.RemoveAt(parts.Count - 1);
                else parts.Add("..");
            }
            else parts.Add(part);
        }
        return string.Join('/', parts);
    }

    public void LoadText(string path, string content, bool overwrite = true)
    {
        path = NormalizePath(path);
        lock (gate)
        {
            if (!overwrite && files.ContainsKey(path)) return;
            files[path] = content;
        }
    }

    public bool Contains(string path)
    {
        lock (gate) return files.ContainsKey(NormalizePath(path));
    }

    public string ReadAllText(string path)
    {
        path = NormalizePath(path);
        lock (gate)
        {
            if (files.TryGetValue(path, out var text)) return text;
            throw new FileNotFoundException($"虚拟文件不存在：{path}", path);
        }
    }

    public bool TryReadText(string path, out string? text)
    {
        path = NormalizePath(path);
        lock (gate) return files.TryGetValue(path, out text);
    }

    public void WriteAllText(string path, string content)
    {
        path = NormalizePath(path);
        lock (gate) files[path] = content.Replace("\r\n", "\n");
        Changed?.Invoke(this, new VfsChangedEventArgs([path], false));
    }

    public bool WriteIfChanged(string path, string content)
    {
        path = NormalizePath(path);
        lock (gate)
        {
            if (files.TryGetValue(path, out var old) && old == content) return false;
            files[path] = content;
        }
        Changed?.Invoke(this, new VfsChangedEventArgs([path], false));
        return true;
    }

    public bool Delete(string path)
    {
        path = NormalizePath(path);
        bool removed;
        lock (gate) removed = files.Remove(path) || dataFiles.Remove(path);
        if (removed) Changed?.Invoke(this, new VfsChangedEventArgs([path], false));
        return removed;
    }

    public void WriteData(string path, string dataUrl)
    {
        path = NormalizePath(path);
        lock (gate) dataFiles[path] = dataUrl;
        Changed?.Invoke(this, new VfsChangedEventArgs([path], true));
    }

    public string? ReadData(string path)
    {
        lock (gate) return dataFiles.GetValueOrDefault(NormalizePath(path));
    }

    public IReadOnlyList<string> EnumerateFiles(string prefix, string extension = ".json")
    {
        prefix = NormalizePath(prefix).TrimEnd('/') + "/";
        lock (gate)
            return files.Keys.Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && x.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public IReadOnlyDictionary<string, string> Snapshot()
    {
        lock (gate) return new Dictionary<string, string>(files, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, string> DataSnapshot()
    {
        lock (gate) return new Dictionary<string, string>(dataFiles, StringComparer.OrdinalIgnoreCase);
    }

    public void Restore(PersistedDemoState state, bool raiseEvent = true)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.TextFiles ??= [];
        state.DataFiles ??= [];
        lock (gate)
        {
            files.Clear();
            foreach (var item in state.TextFiles) files[NormalizePath(item.Key)] = item.Value ?? "";
            dataFiles.Clear();
            foreach (var item in state.DataFiles) dataFiles[NormalizePath(item.Key)] = item.Value ?? "";
        }
        if (raiseEvent) Changed?.Invoke(this, new VfsChangedEventArgs([], true));
    }
}

public sealed class VfsChangedEventArgs : EventArgs
{
    public VfsChangedEventArgs(IReadOnlyList<string> paths, bool reset)
    {
        Paths = paths;
        Reset = reset;
    }

    public IReadOnlyList<string> Paths { get; }
    public bool Reset { get; }
}
