using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Stages;

public partial class Manager
{
    // QA builds create their own disposable game tree and never load a real game.
    internal static int Test()
    {
        string original = Environment.CurrentDirectory;
        string root = Directory.CreateTempSubdirectory("StageManagerQA-").FullName;
        try {
            Environment.CurrentDirectory = root;
            Directory.CreateDirectory("data");
            Directory.CreateDirectory("stages/sub");
            File.WriteAllText("stages/map.sff", "fixture");
            File.WriteAllText("stages/one.def", "[Info]\nname = First\n[BGdef]\nspr = map.sff");
            File.WriteAllText("stages/sub/two.def", "[Info]\nname = Second\n[BGdef]\nspr = stages/map.sff");
            File.WriteAllText("stages/three.def", "[Info]\nname = Third\n[BGdef]\nspr = map.sff");
            const string file = Roster.FileName;
            const string body = "stages/one.def, order=1 ; keep\r\n ; stages/sub/two.def ; note\r\n";
            byte[] initial = [..Encoding.UTF8.Preamble, ..Encoding.UTF8.GetBytes("[Characters]\r\nhero\r\n;"), 0xff,
                ..Encoding.UTF8.GetBytes("\r\n[ExtraStages]\r\n" + body + "[Options]\r\n; end")];
            File.WriteAllBytes(file, initial);
            var stages = Stage.Scan();
            var current = new Roster();
            current.ApplyState(stages);
            Check(stages.Count == 3 && stages.All(s => s.Shared && !s.Bad) && stages.Single(s => s.Selected).Name == "First", "single roster and shared SFF");
            Check(current.Save(stages) == "" && File.ReadAllBytes(file).SequenceEqual(initial), "byte-identical unchanged list");
            File.WriteAllText("data/select_extra.def", "private");
            foreach (var stage in stages) stage.Selected = !stage.Selected;
            string backup = current.Save(stages);
            Check(File.ReadAllBytes(backup).SequenceEqual(initial) && Path.GetFullPath(Roster.History().Single()) == Path.GetFullPath(backup), "full backup");
            var updated = new Roster();
            string text = File.ReadAllText(file);
            Check(updated.Active.SetEquals(["stages/sub/two.def", "stages/three.def"]) && text.Contains(";stages/one.def, order=1 ; keep") && text.Contains(" stages/sub/two.def ; note"), "toggle, append and preserve parameters");
            Check(updated.Save(stages) == "", "idempotent save");
            Reject<IOException>(() => current.Save(stages), "stale write");
            updated.Restore(backup);
            Check(File.ReadAllBytes(file).SequenceEqual(initial) && Roster.History().Count() == 2, "restore mixed encoding and back up before restore");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                Reject<IOException>(() => current.Save(stages), "locked roster");
            Check(File.ReadAllBytes(file).SequenceEqual(initial) && !Directory.GetFiles("data", "*.tmp").Any(), "no partial write");
            foreach (var stage in stages) stage.Selected = false;
            Reject<InvalidOperationException>(() => current.Save(stages), "empty selection");
            Check(File.ReadAllText("data/select_extra.def") == "private", "other roster untouched");
            File.WriteAllText(file, "[ExtraStages]\n[en.ExtraStages]\n");
            Reject<InvalidDataException>(() => new Roster(), "localized roster");
            File.WriteAllText(file, "[ExtraStages]\nstages/../other.def\n");
            Reject<InvalidDataException>(() => new Roster(), "parent reference");
            File.WriteAllText(file, "[ExtraStages]", new UTF8Encoding(true));
            stages[0].Selected = true;
            new Roster().Save(stages);
            Check(new Roster().Active.Contains(stages[0].Id), "BOM and header at EOF");
            File.WriteAllText(file, "[ExtraStages]\nother/custom.def\nstages/one.def\n");
            var custom = new Roster();
            custom.ApplyState(stages);
            foreach (var stage in stages) stage.Selected = true;
            custom.Save(stages);
            Check(custom.Unmanaged == 1 && File.ReadAllText(file).Contains("other/custom.def\n"), "unknown lines preserved");
            File.WriteAllBytes(file, initial);
            Reject<InvalidOperationException>(() => Fighters.Resolve("", ""), "no characters");
            Directory.CreateDirectory("chars/hero");
            File.WriteAllText("chars/hero/hero.def", "[Info]");
            Check(Fighters.Resolve("", "") == new Fighters("hero", "hero") && Fighters.ForCapture("") == "hero", "single character without kfm");
            Directory.CreateDirectory("chars/kfm");
            File.WriteAllText("chars/kfm/kfm.def", "[Info]");
            Check(Fighters.Resolve("", "") == new Fighters("kfm", "hero") && Fighters.Resolve("hero/hero.def", "kfm").P1 == "hero/hero.def", "automatic and custom fighters");
            var app = new Application();
            var window = new Manager();
            int result = 1;
            window.Loaded += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => {
                try {
                    window.VerifyUI();
                    result = 0;
                } catch (Exception e) { Console.Error.WriteLine(e); }
                finally { window.all.Clear(); app.Shutdown(result); }
            });
            return app.Run(window);
        } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally {
            Environment.CurrentDirectory = original;
            Directory.Delete(root, true);
        }
    }

    static void Check(bool pass, string name)
    {
        if (!pass) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }

    static void Reject<T>(Action run, string name) where T : Exception
    {
        try { run(); }
        catch (T) { Check(true, name); return; }
        throw new Exception("FAIL " + name);
    }

    void VerifyUI()
    {
        Check(FindChild<CheckBox>(GridList)?.IsChecked == true && !SaveBtn.IsEnabled, "startup state");
        TabOff.IsChecked = true;
        Check(shown.Count == 2, "disabled filter");
        Search.Text = "Second";
        Check(shown.Single().Name == "Second", "search");
        OpenCard(new Grid { DataContext = shown.Single() }, null!);
        ToggleBig(this, new());
        ClosePreview(this, new());
        TabChanged.IsChecked = true;
        Check(Dirty && SaveBtn.IsEnabled && shown.Single().Name == "Second", "detail selection and pending filter");
        UndoAll(this, new());
        ResetFilters(this, new());
        Check(!Dirty && shown.Count == 3 && !SaveBtn.IsEnabled, "undo");
        NoneShown(this, new());
        Check(!SaveBtn.IsEnabled, "empty list blocked in UI");
        UndoAll(this, new());
    }
}
