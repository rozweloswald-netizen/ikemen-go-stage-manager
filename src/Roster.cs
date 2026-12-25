namespace Stages;

// Keep all bytes outside [ExtraStages] intact, even for mixed-encoding character lists.
sealed class Roster
{
    public const string FileName = "data/select.def";
    const string Backups = Stage.Store + "backups/";
    static readonly UTF8Encoding Utf8 = new(false, true);
    static readonly Regex Header = new(@"(?im)^[ \t]*\[[ \t]*(?<lang>[^\]\r\n;]+\.)?extrastages[ \t]*\][^\n]*(?:\n|\z)");
    static readonly Regex Next = new(@"(?m)^[ \t]*\[");
    static readonly Regex Entry = new(@"(?i)^(?<indent>[ \t]*)(?<comment>;[ \t]*)?(?<path>stages[/\\][^;,\r\n]+?\.def)(?=[ \t]*(?:[;,]|\r?$))");
    readonly byte[] raw;
    readonly int start, end;
    readonly string body, newline;
    readonly Dictionary<string,int> index = new(Stage.Paths);
    public HashSet<string> Active { get; } = new(Stage.Paths);
    public int Unmanaged { get; }

    public Roster(string file = FileName) : this(File.ReadAllBytes(file)) { }

    Roster(byte[] bytes)
    {
        raw = bytes;
        int bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        string text = Encoding.Latin1.GetString(bytes, bom, bytes.Length - bom);
        var header = Header.Match(text);
        if (!header.Success || header.Groups["lang"].Success || header.NextMatch().Success)
            throw new InvalidDataException("需要唯一的 [ExtraStages] 场景段。暂不支持按语言分段的名单。\n" + FileName);
        start = header.Index + header.Length;
        var next = Next.Match(text, start);
        end = (next.Success ? next.Index : text.Length) + bom;
        start += bom;
        newline = text.Contains("\r\n") ? "\r\n" : "\n";
        try { body = Utf8.GetString(bytes, start, end - start); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("[ExtraStages] 场景段需要 UTF-8 编码。名单未修改。", e); }

        var lines = body.Split('\n');
        for (int i = 0; i < lines.Length; i++) {
            var match = Entry.Match(lines[i]);
            if (!match.Success) {
                string trimmed = lines[i].Trim();
                if (trimmed.Length != 0 && !trimmed.StartsWith(';')) Unmanaged++;
                continue;
            }
            string id = Stage.Normal(match.Groups["path"].Value);
            if (id.Contains(':') || id.Split('/').Any(part => part is ".." or "." or ""))
                throw new InvalidDataException("场景路径无效，名单未修改。\n" + id);
            index.TryAdd(id, i);
            if (!match.Groups["comment"].Success && Active.Add(id)) index[id] = i;
        }
    }

    public void ApplyState(List<Stage> all)
    {
        var ids = all.Select(s => s.Id).ToHashSet(Stage.Paths);
        foreach (string id in Active.Except(ids, Stage.Paths)) all.Add(Stage.Missing(id));
        foreach (var stage in all) {
            stage.Order = index.GetValueOrDefault(stage.Id, int.MaxValue);
            stage.Selected = stage.WasOn = Active.Contains(stage.Id);
            stage.Notify(nameof(Stage.Changed));
        }
    }

    public string Save(IReadOnlyList<Stage> all)
    {
        var selected = all.Where(s => s.Selected).ToList();
        if (selected.Count == 0) throw new InvalidOperationException("请至少保留一张场景。");
        foreach (var s in selected) {
            if (s.Error != "" || !File.Exists(s.Id) || (s.Spr != "" && !File.Exists(s.Spr)) || (!s.WasOn && s.Bad))
                throw new InvalidOperationException("场景异常，请检查后重试或取消勾选。\n" + s.Id + "\n" + s.Error + s.CaptureError);
        }
        var enabled = selected.Select(s => s.Id).ToHashSet(Stage.Paths);
        var lines = body.Split('\n');
        for (int i = 0; i < lines.Length; i++) {
            var match = Entry.Match(lines[i]);
            if (!match.Success) continue;
            string id = Stage.Normal(match.Groups["path"].Value);
            var comment = match.Groups["comment"];
            if (!enabled.Contains(id) && !comment.Success)
                lines[i] = lines[i].Insert(match.Groups["indent"].Length, ";");
            else if (enabled.Contains(id) && comment.Success && index[id] == i)
                lines[i] = lines[i].Remove(comment.Index, comment.Length);
        }
        string updated = string.Join('\n', lines);
        var additions = enabled.Except(index.Keys, Stage.Paths).Order(Stage.Paths).ToArray();
        if (additions.Length > 0) {
            if (updated.Length > 0 && !updated.EndsWith('\n')) updated += newline;
            updated += string.Join(newline, additions) + newline;
        }
        var next = WithBody(updated);
        if (!new Roster(next).Active.SetEquals(enabled)) throw new InvalidDataException("场景名单校验失败，未写入。");
        return Write(next);
    }

    byte[] WithBody(string replacement)
    {
        if (replacement.Length > 0) {
            if (raw[start - 1] != '\n') replacement = newline + replacement;
            if (end < raw.Length && !replacement.EndsWith('\n')) replacement += newline;
        }
        return [..raw.AsSpan(0, start), ..Utf8.GetBytes(replacement), ..raw.AsSpan(end)];
    }

    public static IEnumerable<string> History() => !Directory.Exists(Backups) ? [] :
        Directory.EnumerateFiles(Backups, "select.def", SearchOption.AllDirectories).OrderDescending();

    public void Restore(string file)
    {
        var old = new Roster(file);
        foreach (string id in old.Active)
            if (!File.Exists(id)) throw new InvalidDataException("备份中有已移走的场景，无法恢复。\n" + id);
        Write(WithBody(old.body));
    }

    string Write(byte[] next)
    {
        void CheckCurrent() {
            if (!File.ReadAllBytes(FileName).SequenceEqual(raw))
                throw new IOException("名单已被其他程序修改，请重新扫描后再保存。\n" + FileName);
        }
        CheckCurrent();
        if (next.SequenceEqual(raw)) return "";
        string suffix = Guid.NewGuid().ToString("N");
        string dir = Backups + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_fff") + "_" + suffix[..8];
        string backup = Path.Combine(dir, "select.def");
        string tmp = FileName + "." + suffix + ".tmp";
        Directory.CreateDirectory(dir);
        try {
            File.WriteAllBytes(backup, raw);
            File.WriteAllBytes(tmp, next);
            if (!File.ReadAllBytes(backup).SequenceEqual(raw) || !File.ReadAllBytes(tmp).SequenceEqual(next))
                throw new IOException("磁盘校验失败，名单未修改。");
            CheckCurrent();
            File.Replace(tmp, FileName, null);
            if (!File.ReadAllBytes(FileName).SequenceEqual(next))
                throw new IOException("写入后名单内容发生变化。原始备份位于 " + backup);
            return backup;
        } finally { File.Delete(tmp); }
    }
}
