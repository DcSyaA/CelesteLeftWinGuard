# CelesteLeftWinGuard · 蔚蓝左 Win 键守护

一个 [Everest](https://everestapi.github.io/) 模组：**当蔚蓝（Celeste）是前台窗口时，屏蔽键盘左 Windows 键**，避免游戏中误触开始菜单。切到其他应用后左 Win 键立即恢复正常；右 Win 键默认不受影响。

> 这是之前独立工具 KeyGuard 的“蔚蓝模组版”。不需要运行 `KeyGuard.exe`，把模组装进 Everest 即可；配置由 Everest 的模组设置菜单管理。

## 默认配置

首次启用模组时无需任何设置，默认就是：

| 选项 | 默认值 |
| --- | --- |
| 启用按键屏蔽（总开关） | 开 |
| 屏蔽左 Win 键 | 开 |
| 屏蔽右 Win 键 | 关 |
| 仅蔚蓝在前台时生效 | 开 |

即：**Celeste 在前台窗口时屏蔽左 Win；其他应用在前台时左 Win 正常。**

## 安装

1. 找到已安装 Everest 的 Celeste 目录（例如 `D:\SteamLibrary\steamapps\common\Celeste`）。
2. 从 [GitHub Releases](https://github.com/DcSyaA/CelesteLeftWinGuard/releases) 下载 `CelesteLeftWinGuard.zip`（自行构建时位于 `dist\CelesteLeftWinGuard.zip`），放进 Celeste 的 `Mods` 文件夹。不要解压，也不要改文件名。
3. 启动 Everest 版 Celeste。进入 **Mods → CelesteLeftWinGuard** 确认模组已启用；它默认会出现在已启用列表里。
4. 启动游戏后，在 **Options → Mod Options → 左 Win 键守护** 可以随时修改设置，修改立即生效，无需重启。

也可以在本目录运行下面的命令自动构建并安装：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Install
```

如果游戏不在常见 Steam 位置，请加 `-CelestePath "你的 Celeste 目录"`。

## 验证方式

1. 让 Celeste 位于前台（窗口或全屏均可），按左 Win 键：开始菜单不应弹出，游戏可以继续操作。
2. 切到其他应用（如浏览器），按左 Win 键：开始菜单应正常弹出，说明“仅前台时生效”正常。
3. 切回 Celeste，按右 Win 键：默认不被屏蔽。
4. 在 `Mod Options → 左 Win 键守护` 里切换开关，可立即测试各设置项。

## 设置项

可在 **Options → Mod Options → 左 Win 键守护** 中找到（简体中文与英文界面均已提供文案）：

- **启用按键屏蔽**：总开关。
- **屏蔽左 Win 键**：默认开启。
- **屏蔽右 Win 键**：默认关闭，可按需开启。
- **仅蔚蓝在前台时生效**：默认开启；关闭后只要 Celeste 正在运行，无论哪个应用在前台都会屏蔽所选的 Win 键。

设置由 Everest 保存在 `Saves/modsettings-CelesteLeftWinGuard.celeste`，不属于模组安装包。

## 工作原理

- `Load()` 启动一个独立的后台线程，在线程自己的消息循环里安装 `WH_KEYBOARD_LL` 低级键盘钩子；`Unload()` 发送 `WM_QUIT`、退出线程并卸载钩子。
- 钩子只观察左/右 Win 的按键事件；其他按键直接 `CallNextHookEx` 放行，不改变任何游戏输入。
- 每次物理按下只在第一次 key-down 决定“屏蔽”或“放行”，并让 key-up 与该次按下保持一致：
  - 如果左 Win 的 key-down 该被屏蔽，则自动重复和 key-up 也一起吞掉，避免松开时 Start 菜单仍然弹出；
  - 如果 key-down 被放行，后续重复与 key-up 也放行，不会留下卡住的修饰键。
- “Celeste 在前台”通过 `GetForegroundWindow()` 得到窗口，再比较窗口所属进程 PID 与 `GetCurrentProcessId()`，不依赖窗口标题或分辨率。
- 判断设置、前台检查都在钩子回调内直接读取轻量状态，不做进程枚举、文件读写或阻塞操作。
- 安装失败或线程异常会记录到 Celeste 日志，标签为 `CelesteLeftWinGuard`（`log.txt` / `LogHistory` 中可搜索 `CelesteLeftWinGuard`）。

## 限制与注意事项

- **需要现代 Everest（.NET 8 / EverestCore ≥ 1.5935.0）**，即 Celeste 1.4.0.0-fna 的 Everest 安装；本模组在 Everest build 6722 上构建和测试。原版 Celeste（不经过 Everest）不会加载模组。
- 目前只支持 **Windows**（使用 Win32 键盘钩子）。
- `Ctrl+Alt+Del` 等由 Windows 直接处理的安全组合键无法被拦截。
- 只能屏蔽所在的 Windows 键本身；在 Celeste 前台时，使用左 Win 的组合键（如 `Win+D`）同样会被拦截，这是完整屏蔽左 Win 的预期结果。右 Win 不受影响（除非在设置里也打开）。
- 如果其他窗口/系统覆盖层占用了前台窗口（此时 Celeste 不是前台窗口），按照默认的“仅前台时生效”，左 Win 不会被屏蔽。
- 模组只负责 Celeste 进程内的规则；退出游戏或卸载模组后钩子随之移除，系统键盘行为恢复。与他人共享电脑时，离开游戏即恢复。

## 从源码构建

环境：Windows、.NET 8 SDK（或更新；本项目使用 .NET 9 SDK 构建）、已安装现代 Everest 的 Celeste。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -CelestePath "D:\SteamLibrary\steamapps\common\Celeste" -Install
```

脚本会：

1. 自动定位 Celeste（也可用 `CELESTE_HOME` 环境变量或 `-CelestePath` 指定）；
2. 用当前安装的 `Celeste.dll` / `MMHOOK_Celeste.dll` / `FNA.dll` 编译 `Source\CelesteLeftWinGuard.csproj`（net8.0）；
3. 打包 `dist\CelesteLeftWinGuard.zip`（仅含 `everest.yaml`、`bin\CelesteLeftWinGuard.dll/.pdb`、`Dialog\*.txt`）；
4. 使用 `-Install` 时复制到 `Mods\CelesteLeftWinGuard.zip` 并清除旧缓存。

`Source\CelesteLeftWinGuard.csproj` 使用 Everest 官方 Core 模组依赖（MonoMod.RuntimeDetour、MonoMod.Patcher、CelesteAnalyzer、CelesteMod.Publicizer），首次构建会从 NuGet 还原包。

## 项目结构

```text
celeste-leftwin-guard/
├─ Source/
│  ├─ CelesteLeftWinGuard.csproj
│  ├─ CelesteLeftWinGuardModule.cs     # EverestModule + 独立线程低级键盘钩子
│  └─ CelesteLeftWinGuardSettings.cs   # 模组设置定义与默认值
├─ Dialog/
│  ├─ English.txt
│  └─ Simplified Chinese.txt
├─ scripts/build.ps1
├─ everest.yaml                        # 模组元数据、EverestCore 依赖
├─ .everestignore
└─ dist/CelesteLeftWinGuard.zip        # 构建产物：可直接安装的模组包（发布在 GitHub Releases）
```
