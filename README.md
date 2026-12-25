# IKEMEN GO Stage Manager

按实机画面挑选 IKEMEN GO 场景，检查缺失的音乐和素材，一键启动 AI 试玩。保存前自动备份 `data/select.def`。

**[下载 Windows x64 测试版](https://github.com/rozweloswald-netizen/ikemen-go-stage-manager/releases/download/v0.9.0-beta.1/StageManager.exe)** · [查看版本说明和校验值](https://github.com/rozweloswald-netizen/ikemen-go-stage-manager/releases/tag/v0.9.0-beta.1)

![场景管理器主界面。用实机缩略图浏览场景，查看音乐和宽高比，勾选或直接试玩。](docs/images/stage-library.webp)

Browse in-game stage previews, launch AI matches and edit the `[ExtraStages]` section of `data/select.def` with automatic backups. This Windows x64 beta has a Simplified Chinese interface and requires the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8).

## 快速开始

1. 准备 Windows x64、[.NET 8 桌面运行时（x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/8) 和能正常运行的 IKEMEN GO。首次使用建议先在游戏副本上体验。
2. 双击 `StageManager.exe`，选择同时包含 `Ikemen_GO.exe`、`data/select.def` 和 `stages/` 的游戏根目录。将管理器放在引擎旁时会直接打开该目录。窗口标题会显示当前目录。
3. 点「补齐预览」生成实机图，截图期间保持游戏窗口可见。点「试玩」可在所选场景启动一局 AI 对战，未启用的场景也能试玩。

## 看图挑场景

| 大图浏览 · Preview | 筛选与勾选 · Filter |
| --- | --- |
| [![City Dusk View 大图预览，下方显示作者、音乐路径和试玩按钮](docs/images/stage-preview.webp)](docs/images/stage-preview.webp) | [![按 Excahm 文件夹和 16∶9 宽屏筛选出 8 张场景，橙色边框标出 4 张有改动的场景](docs/images/stage-filter.webp)](docs/images/stage-filter.webp) |
| 点击缩略图看大图。用 <kbd>←</kbd> <kbd>→</kbd> 切换，按 <kbd>空格</kbd> 勾选或取消，按 <kbd>Esc</kbd> 返回。 | 用 <kbd>Ctrl</kbd> + <kbd>F</kbd> 搜索名称、别名、作者、路径或音乐。全选、取消和反选只作用于筛选结果。 |

### 保存前核对改动

点「待应用」会清除筛选，集中显示所有改动。下图中有两张场景将停用，两张将启用。停用的场景仍保留在磁盘上。

![待应用列表。四张卡片分别标明将停用或将启用，底部显示改动数量和保存按钮。](docs/images/pending-changes.webp)

按 <kbd>Ctrl</kbd> + <kbd>S</kbd> 或点「保存并应用」，核对目标文件后确认。重新启动游戏后生效。保存前可以「撤销更改」，保存后可从「历史备份」恢复。

> 截图来自 v0.9.0-beta.1 的演示名单，部分场景使用了自定义别名。画面中的场景由 Alice、beterhans、EXShadow、Excahm、Vogel 和 Yzan 等作者制作，下载包不含场景素材。

## 名单和兼容范围

- 只管理 `data/select.def` 中唯一的 `[ExtraStages]` 段，支持 `stages/…def` 路径和分号注释。停用场景只会注释名单行，原地图、音乐和其他名单文件均保留。至少勾选一张场景才能保存。
- 场景段需要使用 UTF-8 或 ASCII。其他段按原始字节保留。加载后如有外部修改，程序会阻止覆盖，请先重新扫描。
- 未识别的行会保留。压缩包、角色绑定场景、其他名单以及按语言划分的场景段不在管理范围内。使用自定义主题时，请确认引擎实际读取的是 `data/select.def`。传统 M.U.G.E.N 引擎不在支持范围内。
- 试玩优先使用 `kfm` 和 `[Characters]` 中能找到 DEF 的角色。只有一个可用角色时双方共用。点「试玩角色」可填写 `chars/` 下的角色目录名或相对 DEF 路径。自动截图优先用 `kfm`，缺少时使用 1P。
- 实机截图依赖兼容的 `save/config.ini`、`external/script/main.lua` 和引擎 Lua 接口。截图使用临时配置，按 1280×720 取景。不同引擎版本的配置项和接口可能不同。比例和动态标记由场景配置估算。

## 数据位置

程序在选定游戏目录下使用 `ikemen_stage_manager/`。`previews/` 和 `thumbnails/` 存放预览图，`settings.json` 保存别名、角色和缩放选项，`errors/` 保存截图错误。`backups/` 下每份备份都是写入前的完整 `select.def`，恢复时只替换当前文件的 `[ExtraStages]` 段。请保留需要的备份。

## 从源码构建

在 Windows 安装 .NET 8 SDK，在仓库根目录运行以下命令。输出为 `publish/StageManager.exe`，需要 .NET 8 桌面运行时。

```powershell
dotnet publish .\src\StageManager.csproj -c Release -o .\publish
```

使用以下命令执行测试。测试会短暂打开管理器窗口，使用自动创建的临时名单和模拟素材，结束后清理临时目录。

```powershell
dotnet run --project .\src\StageManager.csproj --property:QA=true -- --test
```

游戏引擎、场景、人物及音乐由使用者自行准备。
