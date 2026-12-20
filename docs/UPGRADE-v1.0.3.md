# DiceomancerGamepad v1.0.3 升级说明

本次更新修复了手柄按一次 `A` 就可能跳过「四选一」的问题，并为选牌和卡牌奖励加入升级预览。

## 从 v1.0.2 升级

1. 完全退出游戏，解压插件包 `DiceomancerGamepad-v1.0.3.zip`。
2. 将包内的 `BepInEx` 文件夹合并到 `Diceomancer.exe` 所在目录，覆盖 `BepInEx\plugins\DiceomancerGamepad\DiceomancerGamepad.dll`。确保插件目录中只保留一份 DLL。
3. 保留 `BepInEx\config\com.mhx.diceomancer.gamepad.cfg`，无需重新设置键位或长按选项。重启后可在 `BepInEx\LogOutput.log` 中搜索 `Diceomancer Gamepad & QoL v1.0.3 loaded successfully.` 确认版本。

首次安装且未安装 BepInEx 5 x64 的玩家请选择 `DiceomancerGamepad-v1.0.3-Full-WithBepInEx.zip`，按包内安装说明操作。两个包任选其一。

## 选牌和领奖

| 界面 | 操作 |
| --- | --- |
| 卡牌或遗物奖励 | 按 `A` 展开，松开后左右选择，再按 `A` 领取。按住第一次的 `A` 不会直接领取。按 `B` 返回奖励列表 |
| 普通选牌 | 按 `A` 勾选或取消，满足条件后按 `Y` 提交 |
| 选牌和卡牌奖励 | 按住 `RB` 预览升级效果，松开恢复。已升级或无法升级时会显示提示 |

预览不会改变实际领取的卡牌。成功领取卡牌后会显示「已加入牌库」。奖励列表中的 `Y` 用于跳过剩余奖励，请留意界面提示。
