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
        var card = FindChild<CheckBox>(GridList)!;
        var toggle = (System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(card);
        toggle.Toggle();
        Check(!((Stage)card.DataContext).Selected && Dirty && CheckedCount.Text == "0", "accessible checkbox updates the saved selection");
        typeof(CheckBox).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(card, null);
        Check(card.IsChecked == true && !Dirty && CheckedCount.Text == "1", "click and binding stay in sync");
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
        VerifyPresets();
    }

    void VerifyPresets()
    {
        var original = File.ReadAllBytes(Roster.FileName);
        int backups = Roster.History().Count();
        var first = all.Single(s => s.Name == "First");
        var second = all.Single(s => s.Name == "Second");
        var third = all.Single(s => s.Name == "Third");
        static bool NoPrompt(string text, string title) => throw new Exception(text);

        PresetsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(PresetPanel.IsVisible && !Library.IsHitTestVisible && EmptyPresets.IsVisible && !CreatePresetBtn.IsEnabled,
            "open preset panel without prior data");
        PresetName.Text = "  日常对战  ";
        Check(CreatePresetBtn.IsEnabled && !Dirty, "can save already applied selection");
        CreatePresetBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(presets.Items.Single().Name == "日常对战" && !CreatePresetBtn.IsEnabled, "save and trim preset name");
        ClosePresets(this, new());

        Search.Text = "Second";
        AllShown(this, new());
        Check(shown.Count == 1 && first.Selected && second.Selected && Dirty, "edit in filtered view");
        OpenPresets(this, new());
        PresetName.Text = "Match";
        CreatePreset(this, new());
        ClosePresets(this, new());
        var reopened = new PresetStore();
        Check(reopened.Items.Count == 2 && reopened.Items[0].Matches(PresetStore.Selection(all)),
            "two persistent presets include hidden and pending selections");
        Reject<InvalidOperationException>(() => reopened.Save(" match ", all), "case-insensitive name collision");
        Reject<InvalidOperationException>(() => reopened.Save("   ", all), "blank name");
        Reject<InvalidOperationException>(() => reopened.Rename(reopened.Items[0], "日常对战"), "duplicate rename");
        Check(Dirty && SaveBtn.IsEnabled && File.ReadAllBytes(Roster.FileName).SequenceEqual(original), "saving preset leaves pending changes and roster intact");

        OpenPresets(this, new());
        LoadSelection(presets.Items[1], NoPrompt);
        Check(!PresetPanel.IsVisible && Library.IsHitTestVisible && TabOn.IsChecked == true && Search.Text == "" &&
            shown.SequenceEqual([first]) && !Dirty && !SaveBtn.IsEnabled, "exact replace and reset filters");
        third.Selected = true;
        OpenPresets(this, new());
        bool asked = false;
        LoadSelection(presets.Items[0], (_, _) => { asked = true; return false; });
        Check(asked && PresetPanel.IsVisible && third.Selected && !second.Selected, "cancel preserves unsaved combination");
        LoadSelection(presets.Items[0], (_, _) => true);
        Check(first.Selected && second.Selected && !third.Selected && Dirty && SaveBtn.IsEnabled && shown.Count == 2,
            "load replaces rather than merging selections");
        UndoAll(this, new());
        Check(first.Selected && !second.Selected && !Dirty, "undo loaded combination");

        OpenPresets(this, new());
        var pair = presets.Items[0];
        File.Move(second.Id, second.Id + ".moved");
        LoadSelection(pair, (text, _) => { Check(text.Contains(second.Id), "missing stage named in warning"); return false; });
        Check(PresetPanel.IsVisible && first.Selected && !second.Selected, "cancel partial load");
        Reject<InvalidOperationException>(() => LoadSelection(new Preset("Missing", [second.Id]), NoPrompt), "no usable stages leaves selection intact");
        LoadSelection(pair, (_, _) => true);
        Check(!Dirty && first.Selected && !second.Selected && new PresetStore().Items[0].Stages.Length == 2, "skip missing without rewriting preset");
        File.Move(second.Id + ".moved", second.Id);
        Check(new Preset("Case", [second.Id.ToUpperInvariant()]).Resolve(all).Available.Contains(second.Id), "case-insensitive relative stage identity");
        Directory.CreateDirectory(Path.GetDirectoryName(second.ErrorFile)!);
        File.WriteAllText(second.ErrorFile, "fixture");
        Check(pair.Resolve(all).Unavailable.SequenceEqual([second.Id]), "skip unusable new stage");
        File.Delete(second.ErrorFile);
        Check(Roster.History().Count() == backups && File.ReadAllBytes(Roster.FileName).SequenceEqual(original), "preset operations never write roster or backups");

        OpenPresets(this, new());
        UpdateLayout();
        var row = (ContentPresenter)PresetList.ItemContainerGenerator.ContainerFromIndex(0);
        var load = (Button)PresetList.ItemTemplate.FindName("LoadPresetBtn", row);
        Check(load.IsVisible && PresetScroll.ScrollableWidth == 0, "preset rows rendered");
        load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!PresetPanel.IsVisible && Dirty && second.Selected && SaveBtn.IsEnabled, "load button sets pending changes");
        string backup = roster.Save(all);
        Scan();
        Check(!Dirty && roster.Active.SetEquals(pair.Stages) && File.ReadAllBytes(backup).SequenceEqual(original), "apply loaded preset with original backup");
        roster.Restore(backup);
        Scan();
        Check(!Dirty && File.ReadAllBytes(Roster.FileName).SequenceEqual(original), "normal restore after applying preset");
        ResetFilters(this, new());
        NoneShown(this, new());
        OpenPresets(this, new());
        Check(!PresetName.IsEnabled && !CreatePresetBtn.IsEnabled, "empty selection can load but cannot save");
        Reject<InvalidOperationException>(() => presets.Save("empty", all), "empty preset blocked");
        LoadSelection(presets.Items[1], (_, _) => true);

        var store = new PresetStore();
        var renamed = store.Rename(store.Items[0], "比赛专用");
        Check(renamed.Stages.SequenceEqual(pair.Stages), "rename preserves paths");
        var replaced = store.Save(renamed.Name, all, renamed);
        Check(new PresetStore().Items.Count == 2 && replaced.Stages.Length == 1, "overwrite only one preset");
        store.Delete(replaced);
        Check(new PresetStore().Items.Single().Name == "日常对战", "delete only specified preset");
        const string broken = "{malformed";
        File.WriteAllText(PresetStore.FileName, broken);
        Reject<IOException>(() => store.Save("stale", all), "external preset edits protected");
        Reject<InvalidDataException>(() => new PresetStore(), "malformed store reported");
        Check(File.ReadAllText(PresetStore.FileName) == broken && !Directory.EnumerateFiles(Stage.Store, "*.tmp").Any(), "damaged store retained, no temporary files");
    }
}
