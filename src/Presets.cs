using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stages;

// A preset is a snapshot of relative DEF paths. Never use a display name as a file name.
sealed record Preset(string Name, string[] Stages)
{
    public bool Matches(HashSet<string> selected) => Stages.Length == selected.Count && selected.SetEquals(Stages);

    public (HashSet<string> Available, string[] Unavailable) Resolve(IEnumerable<Stage> all)
    {
        var byId = all.ToDictionary(s => s.Id, Stage.Paths);
        var available = new HashSet<string>(Stage.Paths);
        foreach (var id in Stages)
            if (byId.TryGetValue(id, out var stage) && stage.CanApply) available.Add(id);
        return (available, Stages.Where(id => !available.Contains(id)).ToArray());
    }
}

sealed class PresetStore
{
    public const string FileName = Stage.Store + "presets.json";
    public const int MaxNameLength = 40;
    static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    byte[]? original;
    public IReadOnlyList<Preset> Items { get; private set; } = [];

    public PresetStore()
    {
        original = Read();
        if (original == null) return;
        try {
            var presets = JsonSerializer.Deserialize<Preset[]>(original, Json) ?? throw new JsonException();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in presets) {
                if (p == null || string.IsNullOrWhiteSpace(p.Name) || p.Name != p.Name.Trim() ||
                    p.Name.Length > MaxNameLength || p.Name.Any(char.IsControl) || !names.Add(p.Name) ||
                    p.Stages == null || p.Stages.Length == 0 || p.Stages.Any(string.IsNullOrWhiteSpace))
                    throw new JsonException();
            }
            Items = presets.Select(p => p with { Stages = p.Stages.Select(Stage.Normal).Distinct(Stage.Paths).ToArray() }).ToArray();
        } catch (JsonException e) {
            throw new InvalidDataException($"无法读取场景预设，原文件已保留。请检查或移走该文件后重试。\n{Path.GetFullPath(FileName)}", e);
        }
    }

    static byte[]? Read()
    {
        try { return File.ReadAllBytes(FileName); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public static HashSet<string> Selection(IEnumerable<Stage> all) =>
        all.Where(s => s.Selected).Select(s => s.Id).ToHashSet(Stage.Paths);

    public Preset Save(string name, IEnumerable<Stage> all, Preset? replace = null)
    {
        var paths = all.Where(s => s.Selected).OrderBy(s => s.Order).ThenBy(s => s.Id, Stage.Paths)
            .Select(s => s.Id).Distinct(Stage.Paths).ToArray();
        if (paths.Length == 0) throw new InvalidOperationException("请先勾选至少一张场景。");
        return Put(name, paths, replace);
    }

    public Preset Rename(Preset preset, string name) => Put(name, preset.Stages, preset);

    Preset Put(string name, string[] paths, Preset? replace)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > MaxNameLength || name.Any(char.IsControl))
            throw new InvalidOperationException($"请输入 1 至 {MaxNameLength} 个字符的预设名称。");
        if (Items.Any(p => p != replace && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("这个名称已存在。请换个名称，或点已有预设旁的「覆盖」。");
        var saved = new Preset(name, paths);
        Write([saved, ..Items.Where(p => p != replace)]);
        return saved;
    }

    public void Delete(Preset preset) => Write(Items.Where(p => p != preset).ToArray());

    void Write(Preset[] next)
    {
        Directory.CreateDirectory(Stage.Store);
        var data = JsonSerializer.SerializeToUtf8Bytes(next, Json);
        string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllBytes(temp, data);
            var current = Read();
            if (original == null ? current != null : current == null || !original.SequenceEqual(current))
                throw new IOException("预设文件已在其他地方修改，请关闭预设面板并重新打开。");
            File.Move(temp, FileName, overwrite: original != null);
            original = data;
            Items = next;
        } finally { File.Delete(temp); }
    }
}
