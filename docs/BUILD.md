# 从源码构建 Windows 桌面版

[项目首页](../README.md) · [第三方组件与来源](THIRD_PARTY.md) · [English](#english)

普通用户只需下载并运行 [HextechAssistant-0.2.54.exe](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/download/v0.2.54/HextechAssistant-0.2.54.exe)。下面的步骤适合希望核对、修改或重新编译桌面版的开发者。

## 构建范围

公开仓库包含桌面界面、游戏联动、识别、推荐、更新和启动解包的源码。构建脚本从同版本正式 EXE 取得第三方解释器和依赖、已处理的图标与字体、音视频资源及离线数据。它用本地源码替换包内的助手脚本，重新编译 C# 主程序和 C++ 联动程序，并重建每个文件的校验值。

这条路径需要一个可信的发行包作为资源输入。它不包含私人对局录像、内部审核资料和原始美术资源的重制流程。独立构建的时间、压缩设置和程序集信息会影响文件校验值。请勿以本地重编译结果冒充正式发布文件。

## 准备工具

- Windows 10 或 11 x64，启用 .NET Framework 4.8 和 Windows PowerShell 5.1。构建使用系统自带的 C# 编译器、WPF 和 WinMetadata。
- 64 位 Python 3.14，使用其标准库中的 ZIP Zstandard 支持。
- Zig 0.13.0。可以把 `zig.exe` 所在目录加入 PATH，或配置 `LOL_ZIG`。也可预装 Python 包 `ziglang==0.13.0`。
- 建议使用较短的本机路径并预留 3 GB 可用空间，供编译缓存和解包测试使用。首次装工具时需要联网。备齐工具及资源包后即可离线构建。

## 构建与验证

1. 获取与发行标签一致的仓库源码，在根目录新建 `seed` 文件夹。
2. 将 [0.2.54 发行页](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/tag/v0.2.54)的 EXE 与 `SHA256SUMS.txt` 放入 `seed`。保留原始文件名，每次只放一份安装包。校验值必须取自可信的发行页。
3. 从仓库根目录运行以下 PowerShell 命令。带版本号的附件和历史固定文件名均可使用。

```powershell
$files = @(Get-ChildItem -LiteralPath .\seed -File | Where-Object { $_.Name -match '^HextechAssistant(?:-[0-9]{1,4}(?:\.[0-9]{1,4}){2})?\.exe$' })
if ($files.Count -ne 1) { throw "请在 seed 目录保留一份发行包" }
$seed = $files[0]
$pattern = '^[A-Fa-f0-9]{64}\s+\*?' + [regex]::Escape($seed.Name) + '$'
$lines = @(Get-Content -LiteralPath .\seed\SHA256SUMS.txt | Where-Object { $_ -match $pattern })
if ($lines.Count -ne 1) { throw "未找到与文件名匹配的唯一 EXE 校验值" }
$digest = ($lines[0] -split '\s+')[0]
python -B -X utf8 build_standalone.py --seed $seed.FullName --sha256 $digest --check
```

结果写入 `build/HextechAssistant-0.2.54.exe`。输入包保持不变。校验或编译失败时不会替换上次成功的输出。默认版本号为 `0.2.54`，使用 `--version` 指定自定义版本号后，输出文件名也会随之变化。

`--check` 会在一次性工作目录调用新程序的解包逻辑，检查首次解包、缓存复用和解包中断后的恢复，逐项比对解包后的助手脚本，最后用包内 Python 执行离线回归测试。它不启动游戏或安装登录联动。依赖私人录像、截图和旧发布记录的测试在报告中标记为跳过。解包验证结果写入 `build/verified.json`，测试输出写入 `build/tests.log`。常规编译可以省略此选项。

## 源码位置

| 文件 | 用途 |
| --- | --- |
| [`build_standalone.py`](../build_standalone.py) | 从仓库根目录构建并验证 Windows 发行包 |
| [`desktop/`](../desktop/) | C#、XAML 和应用清单，包含 WPF 桌面、设置、数据库、托盘、联动和启动器 |
| [`desktop/LeagueLink.cpp`](../desktop/LeagueLink.cpp) | 随游戏启动与退出的轻量程序 |
| [`src/`](../src/) | 选人、局内显示、OCR、监控和玩家数据更新 |
| [`src/recommendation/`](../src/recommendation/) | Node.js 推荐、统计和装备辅助逻辑 |
| [`tools/`](../tools/) | 版本号、资源整理和打包辅助工具，`bundle_unpack.py` 负责首次解压及文件校验 |
| [`tests/`](../tests/) | 使用模拟输入和正式资源的回归测试 |

游戏运行时的中文屏幕识别需要 Windows 简体中文 OCR 组件。离线测试不证明对局、云端定时发布或每种用户电脑上的完整行为。

## English

[Project overview](README.en.md) · [Third-party notices](THIRD_PARTY.md#english) · [简体中文](#从源码构建-windows-桌面版)

### Build the Windows desktop app from source

To use the app, download and run [HextechAssistant-0.2.54.exe](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/download/v0.2.54/HextechAssistant-0.2.54.exe). The following instructions are for developers who want to inspect, modify or rebuild the desktop app.

### What the build includes

The public repository contains the desktop UI, League integration, recognition, recommendation, update and startup extraction code. The builder reads the embedded archive of a trusted release EXE from the same tag to obtain third-party runtimes and dependencies, prepared icons and fonts, audiovisual assets and offline data. It verifies the inputs, replaces the app scripts with local sources, compiles the C# desktop app and C++ launcher, and rebuilds the file checksums.

The repository does not include private gameplay recordings, internal review materials or a pipeline to recreate the original art. Build timestamps, compression settings and assembly metadata can change the output checksum. Do not present a local rebuild as an official release.

### Prerequisites

- Windows 10 or 11 x64 with .NET Framework 4.8 and Windows PowerShell 5.1. The build uses the system C# compiler, WPF and WinMetadata.
- 64-bit Python 3.14 with ZIP Zstandard support in the standard library.
- Zig 0.13.0. Put the directory containing `zig.exe` on `PATH`, set `LOL_ZIG` to the executable path or install the Python package `ziglang==0.13.0`.
- A short local path and 3 GB of free disk space are recommended for build caches and extraction tests. Initial tool installation may require network access. Once the tools and release files are available, the build can run offline.

### Build and verify

1. Check out the source for the matching release tag and create a `seed` directory at the repository root.
2. Put the original EXE and `SHA256SUMS.txt` from the [0.2.54 release](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/tag/v0.2.54) in `seed`. Keep the original filenames and only one release EXE in that directory. Use checksums from a trusted release page.
3. Run these PowerShell commands from the repository root. The filename check accepts versioned executables and the older fixed filename.

```powershell
$files = @(Get-ChildItem -LiteralPath .\seed -File | Where-Object { $_.Name -match '^HextechAssistant(?:-[0-9]{1,4}(?:\.[0-9]{1,4}){2})?\.exe$' })
if ($files.Count -ne 1) { throw "Place exactly one release EXE in the seed directory" }
$seed = $files[0]
$pattern = '^[A-Fa-f0-9]{64}\s+\*?' + [regex]::Escape($seed.Name) + '$'
$lines = @(Get-Content -LiteralPath .\seed\SHA256SUMS.txt | Where-Object { $_ -match $pattern })
if ($lines.Count -ne 1) { throw "Expected exactly one SHA-256 entry for this EXE" }
$digest = ($lines[0] -split '\s+')[0]
python -B -X utf8 build_standalone.py --seed $seed.FullName --sha256 $digest --check
```

The default output is `build/HextechAssistant-0.2.54.exe`. The input EXE is left intact. If verification or compilation fails, the last successful output stays in place. The default version is `0.2.54`. Passing a custom three-part numeric version with `--version` changes the output filename accordingly.

The optional `--check` flag runs the new executable’s extraction logic in an isolated temporary directory, tests initial extraction, cache reuse and recovery from incomplete extraction, then compares the extracted scripts with the source tree. The bundled Python runs the offline regression suite. Checks do not launch League or register a sign-in task. Tests that require private recordings, screenshots or historical release records are marked as skipped. See `build/verified.json` for extraction results and `build/tests.log` for the test output.

### Source map

| Path | Purpose |
| --- | --- |
| [`build_standalone.py`](../build_standalone.py) | Build and verify the Windows package from the repository root. |
| [`desktop/`](../desktop/) | C#, XAML and app manifest for the WPF desktop, settings, database, tray, League integration and launcher. |
| [`desktop/LeagueLink.cpp`](../desktop/LeagueLink.cpp) | Lightweight helper for starting and exiting with League. |
| [`src/`](../src/) | Champion select, in-game overlays, OCR, monitoring and player data updates. |
| [`src/recommendation/`](../src/recommendation/) | Node.js recommendation, statistics and item logic. |
| [`tools/`](../tools/) | Versioning, resource preparation and packaging. [`bundle_unpack.py`](../tools/bundle_unpack.py) handles initial extraction and file verification. |
| [`tests/`](../tests/) | Regression tests using simulated inputs and release resources. |

Live card recognition requires the Windows Simplified Chinese OCR component. Offline tests do not establish behavior during live matches, scheduled cloud publishing or on every user’s PC.
