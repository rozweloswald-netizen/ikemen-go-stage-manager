namespace Stages;

// IKEMEN accepts a short name or a DEF path relative to chars/.
sealed record Fighters(string P1, string P2)
{
    static string? Find(string value)
    {
        string name = Stage.Normal(value.Trim().Trim('"'));
        if (name.StartsWith("chars/", StringComparison.OrdinalIgnoreCase)) name = name[6..];
        if (name.Length == 0 || name.StartsWith('-') || name.Contains(':') ||
            name.Split('/').Any(part => part is "" or ".." or ".")) return null;
        string file = name.EndsWith(".def", StringComparison.OrdinalIgnoreCase)
            ? name : name + "/" + Path.GetFileName(name) + ".def";
        return File.Exists(Path.Combine("chars", file)) ? name : null;
    }

    static IEnumerable<string> Defaults()
    {
        if (Find("kfm") is string kfm) yield return kfm;
        bool characters = false;
        foreach (string raw in File.ReadLines(Roster.FileName)) {
            string line = raw.Split(';', 2)[0].Trim();
            if (line.StartsWith('[')) {
                characters = line.Equals("[Characters]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (characters && line.Length > 0 && Find(line.Split(',', 2)[0]) is string name) yield return name;
        }
    }

    public static Fighters Resolve(string first, string second)
    {
        string? Configured(string value) => string.IsNullOrWhiteSpace(value) ? null :
            Find(value) ?? throw new InvalidOperationException("找不到角色，请在「试玩角色」中重新选择。\n" + value);
        string? p1 = Configured(first), p2 = Configured(second);
        if (p1 == null || p2 == null) {
            var names = Defaults().Distinct(Stage.Paths).Take(2).ToArray();
            p1 ??= names.FirstOrDefault() ?? p2;
            p2 ??= names.FirstOrDefault(name => !Stage.Paths.Equals(name, p1)) ?? p1;
        }
        if (p1 == null || p2 == null) throw new InvalidOperationException("找不到可用角色。请在「试玩角色」中指定 chars 下的角色 DEF。\n场景浏览和名单管理仍可使用。");
        return new Fighters(p1, p2);
    }

    public static string ForCapture(string first) => Find("kfm") ?? Resolve(first, "").P1;
}
