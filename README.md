# Mission Checkpoints | 战役检查点 (English / 中文)

**English & Chinese supported | 支持中英文**

**[Download Public Beta 1 / 下载公开测试版 1（ZIP）](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/download/v0.1.0-beta.1/MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip)** · **[Watch the demo / 观看演示视频](https://youtu.be/DUshK0mBPKo)** · [Release notes / 发布说明](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/tag/v0.1.0-beta.1) · [English](#english) · [中文介绍](#中文)

*中文介绍请向下滚动。*

---

## English

### 【AI Disclosure】

This mod was designed by the author, coded by AI (OpenAI Codex), and tested through actual gameplay. No AI service is required to play.

### 【Introduction】

Fell at the very last objective? Don't worry, give it another shot! This time, you won't have to start all over again.

This mod introduces two new features to Easy Red 2.

- **Retry Last Checkpoint** — Restart from the beginning of your current mission phase.
- **Restart Mission** — Restart the entire mission without returning to the main menu.

Whether you're still fighting on the battlefield or have unfortunately suffered a defeat, both options are available through the pause menu and the defeat screen.

### 【What Does a Checkpoint Save?】

Whenever a mission enters a new phase, the mod automatically creates a checkpoint and attempts to restore the following information when you retry.

- Current mission phase and objectives
- Remaining reinforcement tickets
- Remaining conquest count and capture cooldown in Push the Frontline missions
- Surviving tanks, aircraft, artillery, mortars, and their crews
- Ammunition and equipment states of certain stationary weapons

When retrying, you will remain on your currently selected faction and can choose a new squad or take control of a friendly tank that survived the previous phase.

### 【Important Notes】

- Checkpoints are only available during the current mission. Leaving the mission clears your checkpoint.
- Building destruction, infantry positions, vehicle health, reinforcement timing, and certain battlefield events may differ from the original battle.
- Retrying from a checkpoint enters Practice Mode. Normal mission completion records and victory achievements may be unavailable.
- Currently supports official single-player missions and full campaigns only. Multiplayer and Steam Workshop missions are unsupported.

### 【Requirements & Downloads】

This mod requires **BepInEx 6 IL2CPP x64**.

If you have already installed my [Artillery Crew mod](https://github.com/Xiaoge-Zhang/easy-red-2-artillery-crew) and it is working correctly, you can skip this section. Both mods can be used together or independently.

1. Visit the [official BepInEx download page](https://builds.bepinex.dev/projects/bepinex_be).
2. Find the tested build **#794** and download `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794+54792c7.zip`.
3. Extract everything inside the archive into your Easy Red 2 installation directory, where `Easy Red 2.exe` is located.
4. Launch the game with an internet connection, wait until you reach the main menu, and then exit. The first launch may take several minutes.

### 【Installation】

1. Download [this mod's ZIP file](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/download/v0.1.0-beta.1/MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip).
2. Right-click Easy Red 2 in your Steam Library and select **Manage → Browse local files**.
3. Drag the `BepInEx` folder from the downloaded archive into your game directory and merge the folders.
4. Launch the game and enjoy!

The final installation path should be `Easy Red 2\BepInEx\plugins\ER2MissionCheckpoints.dll`.

Enter a mission and press ESC to see the two new buttons. The Retry Last Checkpoint button will remain disabled until you reach your first checkpoint.

### 【Uninstallation】

Close the game and delete `ER2MissionCheckpoints.dll`. You can leave BepInEx and your other mods installed.

### 【A Word from the Author】

This mod involves caching and reconstructing the states of a large number of in-game objects. It also doesn't yet support saving checkpoints after exiting the game, so I'm sure there are still plenty of bugs waiting to be discovered.

I originally made this mod to satisfy my own gameplay needs. After all, nobody wants to spend an entire hour fighting through a mission, only to start all over again because they fell one objective short.

So, if you encounter any issues during gameplay, please don't hesitate to report them in the [comments](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/issues)! I'll get to work on fixing them as soon as possible.

*(By which I mean I'll tell Codex about them as soon as possible and let it figure out how to fix them.)*

---

**Current Version**　Public Beta 1 (0.1.0)  
**Tested Game Version**　Easy Red 2 v2.1.2  
**Platform**　Steam | Windows 64-bit | Single Player

Good luck on the battlefield!

---

## 中文

### 【AI 说明】

本模组的功能由作者设计，代码由 AI（OpenAI Codex）编写，并经过实际游戏测试。游玩时无需使用任何 AI 服务。

### 【模组介绍】

倒在了最后一个目标点？没关系，再试一次！这次不用从头打了。

本模组为《Easy Red 2》提供了两项新功能。

- **从检查点重试** — 从当前任务阶段的起点重新开始。
- **重新开始任务** — 从头重新开始当前任务，无需返回主菜单。

无论你正在战斗，还是不幸遭遇战败，都可以在暂停菜单或战败结算界面中使用这两项功能。

### 【检查点保存内容】

每当任务进入新的阶段时，模组会自动创建检查点，并在重试时尽可能恢复以下信息。

- 当前任务阶段及目标
- 剩余增援票数
- 前线推进模式下的剩余攻占次数及占领冷却时间
- 幸存的坦克、飞机、火炮、迫击炮及其乘员
- 部分固定武器的弹药及战场装备状态

重试时将保留当前阵营，并允许玩家重新选择小队，或接管上一阶段幸存的友军坦克。

### 【注意事项】

- 检查点仅在当前任务中有效，退出任务后即会清除。
- 建筑损毁、步兵位置、载具耐久、增援时间及部分战场事件可能与重试前有所不同。
- 从检查点重试将进入练习模式，可能无法获得正常通关记录及胜利成就。
- 目前仅支持游戏自带的单人任务及完整战役，不支持多人游戏和创意工坊任务。

### 【前置模组及下载】

本模组需要 **BepInEx 6 IL2CPP x64**。

如果你已经安装了我的[火炮班组模组（Artillery Crew）](https://github.com/Xiaoge-Zhang/easy-red-2-artillery-crew)，并且能够正常运行，可以直接跳过此步骤。两个模组可以同时使用，也可以独立使用。

1. 前往 [BepInEx 官方下载页面](https://builds.bepinex.dev/projects/bepinex_be)。
2. 找到经过测试的 **#794** 版本，下载 `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794+54792c7.zip`。
3. 将压缩包内的所有内容解压至游戏根目录，即 `Easy Red 2.exe` 所在文件夹。
4. 联网启动一次游戏，等待进入主菜单后退出。首次启动可能需要几分钟。

### 【模组安装】

1. 下载[本模组的压缩包](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/releases/download/v0.1.0-beta.1/MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip)。
2. 在 Steam 游戏库中右键点击 Easy Red 2，选择 **管理 → 浏览本地文件**。
3. 将压缩包内的 `BepInEx` 文件夹拖入游戏根目录，合并同名文件夹。
4. 启动游戏，享受战斗！

安装完成后，文件路径应为 `Easy Red 2\BepInEx\plugins\ER2MissionCheckpoints.dll`。

进入任务并按下 ESC，即可看到新增的两个按钮。首次完成阶段切换之前，检查点重试按钮为灰色，属于正常现象。

### 【卸载方法】

退出游戏，删除 `ER2MissionCheckpoints.dll` 即可，无需删除 BepInEx 或其他模组。

### 【作者的话】

由于本模组涉及大量游戏物体的状态缓存与重构，目前也尚未实现退出游戏后的检查点存档功能，因此难免还存在不少问题。

制作这个模组的初衷主要是为了满足我个人的游玩需求，毕竟谁也不想辛辛苦苦打了一个小时，最后因为差一个目标点而从头再来。

所以，如果各位在游玩过程中遇到任何问题，请不要犹豫，直接在[评论区](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/issues)反馈！我会第一时间着手解决。

*（实际上是第一时间告诉 Codex，然后让它解决。）*

---

**当前版本**　Public Beta 1（0.1.0）  
**测试游戏版本**　Easy Red 2 v2.1.2  
**运行平台**　Steam | Windows 64 位 | 单人游戏

祝各位战斗顺利！

---

[Installation & troubleshooting / 安装与排错](Release/PublicBeta1/START-HERE-MissionCheckpoints.txt) · [Build from source / 从源码构建](BUILD.md) · [Report a bug / 反馈问题](https://github.com/Xiaoge-Zhang/easy-red-2-mission-checkpoints/issues/new/choose)
