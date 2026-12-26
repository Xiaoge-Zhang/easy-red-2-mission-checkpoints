# Building Mission Checkpoints | 从源码构建

For installation, use the [player ZIP](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/download/v0.1.0-beta.1/MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip). These steps are for developers.

## English

1. Install Easy Red 2 on Steam for Windows x64. This release was tested with game version 2.1.2 and BepInEx 6 Unity IL2CPP x64 build 794. [Install BepInEx](README.md#english), launch the game once while online, and exit at the main menu. The build uses local assemblies from `dotnet`, `BepInEx\core`, and `BepInEx\interop`.
2. Clone or extract this repository to `<game folder>\Modding\MissionCheckpoints`. The build and mission inventory scripts look for the game two directories above the repository.
3. Use PowerShell with Visual Studio 2022 or Build Tools (Roslyn with C# 10). Tests also use Python 3 on PATH as `python` and the .NET 6 runtime through `dotnet`. Run the commands below in the repository root.

```powershell
.\Build.ps1 -Test
.\Package.ps1
```

- `Build.ps1` alone compiles `bin\ER2MissionCheckpoints.dll`. If needed, pass `-Compiler` with the path to Roslyn's `csc.exe`.
- `-Test` reads mission metadata from your local installation, runs checkpoint simulations and checks game method signatures. It does not launch the game.
- `Package.ps1` rebuilds, runs the checks and creates the player ZIP and `SHA256SUMS.txt` under `Release\PublicBeta1\Player`. It stops if a different archive already exists under that name.
- Neither script installs the mod. No game or loader binaries are included in this repository.

## 中文

玩家请直接下载[安装包](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/download/v0.1.0-beta.1/MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip)。以下步骤供开发者使用。

1. 准备 Steam 版《Easy Red 2》（Windows 64 位）。测试环境为游戏 2.1.2 和 BepInEx 6 Unity IL2CPP x64 第 794 版。按[中文说明](README.md#中文)安装前置，联网启动一次游戏，进入主菜单后退出。构建脚本会读取本地的 `dotnet`、`BepInEx\core` 和 `BepInEx\interop`。
2. 将仓库克隆或解压到 `<游戏目录>\Modding\MissionCheckpoints`。脚本会向上查找两级目录定位游戏。
3. 准备 PowerShell、Visual Studio 2022 或 Build Tools（支持 C# 10 的 Roslyn）。测试还需要能通过命令行运行的 Python 3（`python`）和 .NET 6 运行时（`dotnet`）。在仓库根目录运行上面的两条命令。

单独运行 `Build.ps1` 会生成 `bin\ER2MissionCheckpoints.dll`。可通过 `-Compiler` 指定 Roslyn 的 `csc.exe` 路径。加上 `-Test` 会读取本地任务信息、运行模拟测试并检查游戏方法签名。

`Package.ps1` 会重新编译、运行测试，并在 `Release\PublicBeta1\Player` 生成安装包和校验文件。如果存在同名但内容不同的压缩包，打包会停止。两个脚本都不会启动游戏或安装模组。仓库不包含游戏和加载器的二进制文件。
