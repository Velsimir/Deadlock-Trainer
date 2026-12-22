namespace DeadlockTrainer.Launcher;

public static class GameInfoPatcher
{
    const string ModsSearchPath = "citadel/deadworks_mods";
    const string AddonRoot = "citadel/deadworks_addons";
    const string AnchorPath = "citadel";
    const string BlockStart = "// Deadworks Launcher - Start";
    const string BlockEnd = "// Deadworks Launcher - End";
    const string BackupName = "gameinfo.gi.deadworks.bak";
    const string TempName = "gameinfo.gi.deadworks.tmp";

    public static string FilePath(string deadlockDir)
    {
        return Path.Combine(deadlockDir, "game", "citadel", "gameinfo.gi");
    }

    public static string BootstrapPath(string deadlockDir)
    {
        return Path.Combine(deadlockDir, "game", "citadel", "deadworks_mods", "pak01_dir.vpk");
    }

    public static bool BootstrapInstalled(string deadlockDir)
    {
        return File.Exists(BootstrapPath(deadlockDir));
    }

    public static bool EnsurePatched(string deadlockDir)
    {
        var path = FilePath(deadlockDir);
        var content = File.ReadAllText(path);
        var patched = Render(content);
        if (patched == content) return false;
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new InvalidOperationException(L.T("Файл gameinfo.gi помечен «только для чтения», без его правки меню в игре не появится. Сними пометку в свойствах файла: ", "The file gameinfo.gi is read-only, and the in-game menu needs it changed. Clear the mark in the file properties: ") + path);

        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(Path.Combine(deadlockDir, "game", "citadel", "deadworks_mods"));
        var backup = Path.Combine(folder, BackupName);
        if (!File.Exists(backup)) File.WriteAllText(backup, content);

        var temp = Path.Combine(folder, TempName);
        File.WriteAllText(temp, patched);
        File.Move(temp, path, overwrite: true);
        return true;
    }

    public static bool RemoveBlock(string deadlockDir)
    {
        var path = FilePath(deadlockDir);
        if (!File.Exists(path)) return false;

        var content = File.ReadAllText(path);
        var cleaned = RenderWithoutBlock(content);
        if (cleaned == content) return false;

        var temp = Path.Combine(Path.GetDirectoryName(path)!, TempName);
        File.WriteAllText(temp, cleaned);
        File.Move(temp, path, overwrite: true);
        return true;
    }

    public static string RenderWithoutBlock(string content)
    {
        var lines = SplitLines(content);
        var (open, close) = LocateSearchPaths(lines);

        var kept = new List<string>();
        var inBlock = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var inside = i > open && i < close;
            var trimmed = lines[i].Trim();
            if (inside && trimmed.StartsWith(BlockStart, StringComparison.Ordinal))
            {
                inBlock = true;
                continue;
            }

            if (inside && inBlock)
            {
                if (trimmed.StartsWith(BlockEnd, StringComparison.Ordinal)) inBlock = false;
                continue;
            }

            kept.Add(lines[i]);
        }

        return inBlock ? content : string.Concat(kept);
    }

    public static string Render(string content)
    {
        var lines = SplitLines(content);
        var (open, close) = LocateSearchPaths(lines);

        var kept = new List<string>();
        var inBlock = false;
        var removedInside = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var inside = i > open && i < close;
            var trimmed = lines[i].Trim();
            var drop = false;
            if (inside && trimmed.StartsWith(BlockStart, StringComparison.Ordinal))
            {
                inBlock = true;
                drop = true;
            }
            else if (inside && trimmed.StartsWith(BlockEnd, StringComparison.Ordinal))
            {
                inBlock = false;
                drop = true;
            }
            else if (inside && (inBlock || IsOwnedEntry(lines[i])))
            {
                drop = true;
            }

            if (drop) removedInside++;
            else kept.Add(lines[i]);
        }
        close -= removedInside;

        var hasMod = false;
        var hasWrite = false;
        var insertAt = close;
        var foundGame = false;
        for (var i = open + 1; i < close; i++)
        {
            var key = FirstToken(kept[i]);
            if (key == null) continue;
            if (key.Equals("Mod", StringComparison.OrdinalIgnoreCase)) hasMod = true;
            else if (key.Equals("Write", StringComparison.OrdinalIgnoreCase)) hasWrite = true;
            else if (!foundGame && key.Equals("Game", StringComparison.OrdinalIgnoreCase))
            {
                insertAt = i;
                foundGame = true;
            }
        }

        var indent = foundGame ? IndentOf(kept[insertAt]) : "";
        if (indent.Length == 0) indent = IndentOf(kept[open]) + "\t";
        var newline = kept[open].EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        var block = new List<string> { indent + BlockStart + newline, Entry(indent, "Game", ModsSearchPath, newline) };
        if (!hasMod) block.Add(Entry(indent, "Mod", AnchorPath, newline));
        if (!hasWrite) block.Add(Entry(indent, "Write", AnchorPath, newline));
        block.Add(Entry(indent, "addonroot", AddonRoot, newline));
        block.Add(indent + BlockEnd + newline);

        if (insertAt > 0 && !kept[insertAt - 1].EndsWith('\n')) kept[insertAt - 1] += newline;
        kept.InsertRange(insertAt, block);
        return string.Concat(kept);
    }

    static (int Open, int Close) LocateSearchPaths(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var key = FirstToken(lines[i]);
            if (key == null || !key.Equals("SearchPaths", StringComparison.OrdinalIgnoreCase)) continue;

            var depth = 0;
            var open = -1;
            for (var j = i; j < lines.Count; j++)
            {
                var code = StripComment(lines[j]);
                foreach (var c in code)
                {
                    if (c == '{')
                    {
                        if (depth == 0) open = j;
                        depth++;
                    }
                    else if (c == '}')
                    {
                        depth--;
                        if (depth == 0 && open >= 0) return (open, j);
                    }
                }
            }
        }

        throw new InvalidOperationException(L.T("В gameinfo.gi не найден раздел SearchPaths.", "SearchPaths section not found in gameinfo.gi."));
    }

    static bool IsOwnedEntry(string line)
    {
        var key = FirstToken(line);
        if (key == null) return false;
        if (key.Equals("addonroot", StringComparison.OrdinalIgnoreCase)) return true;
        return key.Equals("Game", StringComparison.OrdinalIgnoreCase) && string.Equals(ValueToken(line), ModsSearchPath, StringComparison.OrdinalIgnoreCase);
    }

    static string Entry(string indent, string key, string value, string newline)
    {
        return indent + key.PadRight(20) + value + newline;
    }

    static string IndentOf(string line)
    {
        var stripped = line.TrimStart();
        return stripped.Length == 0 ? "" : line[..(line.Length - stripped.Length)];
    }

    static string StripComment(string line)
    {
        var index = line.IndexOf("//", StringComparison.Ordinal);
        return index < 0 ? line : line[..index];
    }

    static string[] Tokens(string line)
    {
        return StripComment(line).Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    static string? FirstToken(string line)
    {
        var tokens = Tokens(line);
        return tokens.Length == 0 ? null : tokens[0].Trim('"');
    }

    static string? ValueToken(string line)
    {
        var tokens = Tokens(line);
        return tokens.Length < 2 ? null : tokens[1].Trim('"');
    }

    static List<string> SplitLines(string content)
    {
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] != '\n') continue;
            lines.Add(content[start..(i + 1)]);
            start = i + 1;
        }
        if (start < content.Length) lines.Add(content[start..]);
        return lines;
    }
}
