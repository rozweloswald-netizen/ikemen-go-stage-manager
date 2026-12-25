# IKEMEN GO Stage Manager

一个用于 Windows 的 IKEMEN GO 场景管理器。按实机预览挑选场景，检查缺失的音乐和素材，启动 AI 试玩，并把勾选结果保存到游戏名单。界面为简体中文。

**[下载 Windows x64 测试版](https://github.com/rozweloswald-netizen/ikemen-go-stage-manager/releases/download/v0.9.0-beta.1/StageManager.exe)** · [查看版本说明和校验值](https://github.com/rozweloswald-netizen/ikemen-go-stage-manager/releases/tag/v0.9.0-beta.1)

Browse in-game stage previews, launch AI matches and edit the `[ExtraStages]` section of `data/select.def` with automatic backups. This Windows x64 beta has a Simplified Chinese interface and requires the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8).

## 快速开始

1. 准备 Windows x64、[.NET 8 桌面运行时（x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/8) 和能正常运行的 IKEMEN GO。首次使用建议先在游戏副本上体验。
2. 双击 `StageManager.exe`，选择同时包含 `Ikemen_GO.exe`、`data/select.def` 和 `stages/` 的游戏根目录。将管理器放在引擎旁时会直接打开该目录。窗口标题会显示当前目录。
3. 点「补齐预览」生成实机图，截图期间保持游戏窗口可见。也可以直接浏览名单。点「试玩」可用当前场景启动一局 AI 对战。
4. 点卡片看大图，用左右方向键切换，空格勾选或取消，Esc 回到列表。按 Ctrl + F 搜索名称、别名、作者、路径或音乐。全选、取消和反选只作用于当前结果。
5. 在「待应用」里核对更改，按 Ctrl + S 或点「保存并应用」，确认目标文件。重新启动游戏后生效。保存前会自动备份，可从「历史备份」恢复。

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

项目仅包含管理器代码和图标。游戏引擎、场景、人物及音乐由使用者自行准备。
