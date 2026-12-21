# DiceomancerGamepad v1.0.4 升级说明

## 从 v1.0.3 升级

1. 完全退出游戏，解压插件包 `DiceomancerGamepad-v1.0.4.zip`。
2. 将包内的 `BepInEx` 文件夹合并到 `Diceomancer.exe` 所在目录，覆盖 `BepInEx\plugins\DiceomancerGamepad\DiceomancerGamepad.dll`。请确认插件目录里只有一份同名 DLL。
3. 保留 `BepInEx\config\com.mhx.diceomancer.gamepad.cfg`。原有改键和长按设置会继续生效。
4. 重启后在 `BepInEx\LogOutput.log` 搜索 `Diceomancer Gamepad & QoL v1.0.4 loaded successfully.`，确认新版已加载。

首次安装且没有 BepInEx 5 x64 的玩家，请选 `DiceomancerGamepad-v1.0.4-Full-WithBepInEx.zip`，按包内安装说明操作。两个包任选其一。

## 手柄操作变化

| 界面 | 操作 |
| --- | --- |
| 中间界 | `X` 准备，短按 `RB` 升级，`Y` 出发，`Menu` 开关设置。仍可用方向键选择入口，按 `A` 进入 |
| 能量球 | 方向键选球，`A` 放入或取回，`Y` 确认，`B` 返回。提示贴在对应按钮旁 |
| 衍生牌 | 有多张时按下 `RS` 循环查看。详情已锁定时先按 `LS` 解锁 |
| 骰子改数 | 短按 `RB` 依次拉起手牌，末尾回到第一张。`B` 收回手牌，松开再长按才会放弃改数并消耗骰子 |
| 放弃本局 | 暂停菜单中出现放弃按钮时，短按 `RB` 打开确认，`Y` 放弃，`B` 取消。主菜单放弃旧进度也用 `Y / B` 确认或取消 |
| 结算 | `X` 打开日志，`B` 关闭日志。结算页对应按钮可用时，`Y` 回中间界，`B` 回主菜单 |

修复了改数时跳过第二张手牌、拉牌动画中误选场上数字、连续选数时丢失手牌位置的问题。剧情选项减少重复提交，小游戏、法力配色和日志等页面改用就近的按键提示。

## 改数后快速 SL

`LB + 长按 RB` 重开本场，`LB + 长按 LT` 回地图。刚提交改数或关闭设置时，插件会等待结算和界面切换完成。超过 3 秒仍未就绪，或等待期间切换场景、重新打开设置，插件会取消本次读档。等操作结束后再试即可。

如果仍出现空引用报错，请在下次启动游戏前保留发生问题的电脑上的 `BepInEx\LogOutput.log`。查找 `QuickSL requested`、`QuickSL cancelled` 或 `QuickSL exception` 附近的记录，并注明当时选择了重开本场还是回地图。

完整按键表见 [README](../README.md)。
