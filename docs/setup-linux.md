# Linux 开发环境配置

tML-Pocket-Launcher 的构建由 Gradle、CMake 和一组 PowerShell 脚本组成。
Windows 之外需要 **PowerShell 7（`pwsh`）**，因为 Gradle 和 CMake 都会执行
仓库里的 `.ps1` 脚本。目标产物始终是 Android **arm64-v8a** APK，与本机架构无关。

## 一键配置

```bash
git clone --recurse-submodules https://github.com/FireworkSky/tML-Pocket-Launcher.git
cd tML-Pocket-Launcher
bash scripts/setup-environment.sh
```

脚本只检查和配置，不擅自安装软件。它会检查或写入：

| 项目 | 处理方式 |
| ---- | ---- |
| Git / .NET SDK 10 / JDK 21 / Node 22+ / pwsh | 检测并报告缺失项 |
| Android SDK（platform 37、CMake 3.22.1、NDK 30.0.14904198 rc1） | 自动用 sdkmanager 补齐缺失包并接受许可 |
| `android/local.properties` | 写入检测到的 `sdk.dir` |
| `~/.gradle/gradle.properties` | 写入本机的 `org.gradle.java.home` |
| `external/` 原生子模块 | `git submodule update --init --recursive` |
| `ui/launcher` 前端依赖 | 缺依赖时执行 `npm ci` |
| tModLoader 编译引用 | 调用 `prepare-game-references.ps1` |
| 托管解决方案 | 执行一次 `dotnet build MobileLauncher.slnx -c Release` 验证 |

### 需要自动安装缺失软件时

```bash
bash scripts/setup-environment.sh --install
```

`--install` 会在每个缺失项前询问（`-y` 全部同意）：

- **.NET SDK 10**：用官方 `dotnet-install.sh` 装到 `~/.dotnet`（记得把
  `~/.dotnet` 和 `~/.dotnet/tools` 加进 `PATH`，并设 `DOTNET_ROOT=~/.dotnet`）。
- **JDK 21**：用系统包管理器（apt / dnf / pacman / zypper / brew），需要 sudo。
- **Node 22+**：NodeSource 或系统包管理器。
- **PowerShell 7**：优先系统包管理器（Ubuntu 会自动加 Microsoft 软件源），
  失败才退回 `dotnet tool install --global PowerShell`。推荐系统包，
  因为从 GUI 启动的 Android Studio 通常读不到 `~/.dotnet/tools`。
- **Android SDK**：机器上没有 SDK 时可自动下载命令行工具到 `~/Android/Sdk`
  （需要 `curl` 和 `unzip`）。

## tModLoader 编译引用

构建需要一份**预编译**的 tModLoader 发行版目录（包含 `tMLMod.targets`、
`tModLoader.dll` 和 `Libraries/`），不是 tML 源码目录。三种提供方式：

```bash
bash scripts/setup-environment.sh --tml-root /path/to/tModLoader
# 或
export TML_ROOT=/path/to/tModLoader
# 或不传参，交互式输入；之后记住在 build/game-references/source.txt
```

推荐 tML `2026.09.3.1`（与当前验证记录一致）。

## 构建 APK

```bash
cd android
./gradlew :app:assembleDebug --console=plain
```

产物：`android/app/build/outputs/apk/debug/app-arm64-v8a-debug.apk`

也可以一步完成环境配置和构建：

```bash
bash scripts/setup-environment.sh --install --build
```

## Android Studio / 终端注意事项

- **从 GUI 启动的 Android Studio 不继承 shell 的 `PATH` 和 `JAVA_HOME`。**
  脚本已把 JDK 路径写入 `~/.gradle/gradle.properties`，因此 Gradle 的 JVM
  不依赖环境变量；但 `pwsh`、Android SDK 和 NDK 必须装在 Android Studio
  能找到的标准位置，必要时从终端启动 Android Studio。
- 脚本是幂等的，配好后重复运行只做检查。
- Windows 的 `gradlew.bat` 与 `setup-environment.cmd` 保持不变；
  Linux/macOS 用 `./gradlew` 和本脚本。

## 验证范围

Windows 侧（`setup-environment.ps1` + Gradle 构建）已在真机上跑通。
Linux 侧脚本通过了 bash 语法和关键逻辑测试，但**完整构建尚未在真实 Linux
机器上验证**。首次运行如遇问题，请把脚本输出和 `./gradlew` 的错误贴到 Issue。
