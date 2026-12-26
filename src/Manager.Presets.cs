using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Stages;

public partial class Manager
{
    sealed record PresetRow(Preset Preset, Stage? Sample, bool Matches, bool CanOverwrite);
    PresetStore presets = null!;
    int presetSelectionCount;

    void OpenPresets(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        Try(() => {
            presets = new PresetStore();
            PresetName.Clear();
            RefreshPresets("");
            Library.IsHitTestVisible = false;
            PresetPanel.Visibility = Visibility.Visible;
            if (!PresetName.Focus()) ClosePresetsBtn.Focus();
        });
    }

    void RefreshPresets(string message)
    {
        // Always use the entire selection, including cards hidden by the current filter.
        var selected = PresetStore.Selection(all);
        var byId = all.ToDictionary(s => s.Id, Stage.Paths);
        presetSelectionCount = selected.Count;
        PresetInfo.Text = selected.Count == 0 ? "请先返回列表，勾选至少一张场景后再保存。" :
            $"保存当前勾选的全部 {selected.Count} 张场景，包括筛选范围外的场景。";
        PresetName.IsEnabled = selected.Count > 0;
        UpdateCreateButton();
        PresetMessage.Text = message;
        PresetCount.Text = $"我的预设  ·  {presets.Items.Count}";
        EmptyPresets.Visibility = presets.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PresetList.ItemsSource = presets.Items.Select(p => {
            var sample = p.Stages.Select(id => byId.GetValueOrDefault(id)).FirstOrDefault(s => s != null && File.Exists(s.Thumb));
            bool match = p.Matches(selected);
            return new PresetRow(p, sample, match, !match && selected.Count > 0);
        }).ToArray();
        PresetScroll.ScrollToTop();
    }

    void ClosePresets(object sender, RoutedEventArgs e)
    {
        PresetPanel.Visibility = Visibility.Collapsed;
        PresetList.ItemsSource = null;
        Library.IsHitTestVisible = true;
        PresetsBtn.Focus();
    }

    void UpdateCreateButton() => CreatePresetBtn.IsEnabled = presetSelectionCount > 0 && !string.IsNullOrWhiteSpace(PresetName.Text);
    void PresetNameChanged(object sender, TextChangedEventArgs e) => UpdateCreateButton();
    void PresetNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !CreatePresetBtn.IsEnabled) return;
        e.Handled = true;
        CreatePreset(sender, e);
    }

    void CreatePreset(object sender, RoutedEventArgs e) => Try(() => {
        var saved = presets.Save(PresetName.Text, all);
        PresetName.Clear();
        RefreshPresets($"已保存「{saved.Name}」");
    });

    static Preset ChosenPreset(object sender) => ((PresetRow)((Button)sender).DataContext).Preset;

    void RenamePreset(object sender, RoutedEventArgs e) => Try(() => {
        var p = ChosenPreset(sender);
        var field = new TextBox { Text = p.Name, MaxLength = PresetStore.MaxNameLength };
        field.SelectAll();
        if (!Prompt("重命名预设", "为这套场景输入新名称。", field, "重命名")) return;
        var renamed = presets.Rename(p, field.Text);
        RefreshPresets($"已重命名为「{renamed.Name}」");
    });

    void OverwritePreset(object sender, RoutedEventArgs e) => Try(() => {
        var p = ChosenPreset(sender);
        if (!Confirm($"用当前勾选的 {presetSelectionCount} 张场景覆盖「{p.Name}」？\n\n预设原有的 {p.Stages.Length} 张场景记录将被替换。游戏名单保持不变。", "覆盖预设")) return;
        presets.Save(p.Name, all, p);
        RefreshPresets($"已更新「{p.Name}」");
    });

    void DeletePreset(object sender, RoutedEventArgs e) => Try(() => {
        var p = ChosenPreset(sender);
        if (!Confirm($"删除预设「{p.Name}」？\n\n当前勾选、游戏名单和场景文件都会保留。", "删除预设")) return;
        presets.Delete(p);
        RefreshPresets($"已删除「{p.Name}」");
    });

    void LoadPreset(object sender, RoutedEventArgs e) => Try(() => LoadSelection(ChosenPreset(sender), Confirm));

    void LoadSelection(Preset preset, Func<string, string, bool> confirm)
    {
        var (available, unavailable) = preset.Resolve(all);
        if (available.Count == 0)
            throw new InvalidOperationException($"「{preset.Name}」中的场景均已移走或异常，当前勾选保持不变。请检查文件并重新扫描。");

        var selected = PresetStore.Selection(all);
        var warnings = new List<string>();
        if (Dirty && !selected.SetEquals(available) && !presets.Items.Any(p => p.Matches(selected)))
            warnings.Add("当前有尚未应用的勾选，载入会替换这些改动。可以先取消并保存为新预设。");
        if (unavailable.Length > 0) {
            string examples = string.Join("\n", unavailable.Take(4));
            if (unavailable.Length > 4) examples += "\n…";
            warnings.Add($"将跳过 {unavailable.Length} 张缺失或异常的场景，原预设会保留。\n{examples}");
        }
        if (warnings.Count > 0 && !confirm(string.Join("\n\n", warnings) +
            $"\n\n载入「{preset.Name}」中的 {available.Count} 张可用场景？", "载入场景预设")) return;

        foreach (var stage in all) stage.Selected = available.Contains(stage.Id);
        ClosePresets(this, new());
        updating = true;
        Search.Clear(); Folders.SelectedIndex = 0; Aspect.SelectedIndex = 0; TabOn.IsChecked = true;
        updating = false;
        Refresh();
        Tip.Text = $"已载入「{preset.Name}」" + (unavailable.Length > 0 ? $"，跳过 {unavailable.Length} 张" : "") +
            (Dirty ? "。点击「保存并应用」更新游戏。" : "，与游戏名单一致。");
    }
}
