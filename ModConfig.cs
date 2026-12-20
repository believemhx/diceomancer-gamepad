using BepInEx.Configuration;
using DiceomancerGamepad.UI;
using UnityEngine;

namespace DiceomancerGamepad
{
    public enum BattleKey
    {
        B = XboxIcon.B,
        X = XboxIcon.X,
        Y = XboxIcon.Y,
        RT = XboxIcon.RT
    }

    public static class ModConfig
    {
        public static ConfigEntry<bool> EnableGamepad { get; private set; }
        public static ConfigEntry<bool> ShowButtonPrompts { get; private set; }
        public static ConfigEntry<float> StickDeadzone { get; private set; }
        public static ConfigEntry<float> VirtualCursorSpeed { get; private set; }
        public static ConfigEntry<float> RepeatInitialDelay { get; private set; }
        public static ConfigEntry<float> RepeatInterval { get; private set; }
        private static readonly BattleKey[] BattleKeys = (BattleKey[])System.Enum.GetValues(typeof(BattleKey));
        public static ConfigEntry<BattleKey> ManaButton { get; private set; }
        public static ConfigEntry<BattleKey> EndTurnButton { get; private set; }

        public static void CycleBattleButton(bool mana, int direction)
        {
            var binding = mana ? ManaButton : EndTurnButton;
            var other = mana ? EndTurnButton : ManaButton;
            int index = System.Array.IndexOf(BattleKeys, binding.Value);
            do
            {
                index = (index + (direction < 0 ? -1 : 1) + BattleKeys.Length) % BattleKeys.Length;
            } while (BattleKeys[index] == other.Value);
            binding.Value = BattleKeys[index];
        }

        public static ConfigEntry<bool> RequireHoldToConvertMana { get; private set; }
        public static ConfigEntry<bool> RequireHoldToEndTurn { get; private set; }

        public static ConfigEntry<bool> EnableQuickSL { get; private set; }
        public static ConfigEntry<KeyCode> QuickSLKeyboardKey { get; private set; }
        public static ConfigEntry<KeyCode> QuickSLMapKeyboardKey { get; private set; }
        public static ConfigEntry<float> QuickSLGamepadHoldSeconds { get; private set; }
        public static ConfigEntry<bool> BypassSaveLoadCurse { get; private set; }

        public static ConfigEntry<bool> EnableBackgroundMute { get; private set; }
        public static ConfigEntry<bool> DisableBackgroundParallax { get; private set; }

        public static void Bind(ConfigFile config)
        {
            EnableGamepad = config.Bind("Gamepad", "EnableGamepad", true,
                "启用 Xbox 手柄支持");
            ShowButtonPrompts = config.Bind("Gamepad", "ShowButtonPrompts", true,
                "显示底部与焦点处的 Xbox 按键图标提示");
            StickDeadzone = config.Bind("Gamepad", "StickDeadzone", 0.32f,
                "摇杆死区 (0.1 ~ 0.6)");
            VirtualCursorSpeed = config.Bind("Gamepad", "VirtualCursorSpeed", 1050f,
                "右摇杆虚拟指针移动速度 (像素/秒)");
            RepeatInitialDelay = config.Bind("Gamepad", "RepeatInitialDelay", 0.30f,
                "长按方向键/摇杆首次连发延迟 (秒)");
            RepeatInterval = config.Bind("Gamepad", "RepeatInterval", 0.11f,
                "长按方向键/摇杆连发间隔 (秒)");
            ManaButton = config.Bind("Gamepad", "ManaButton", BattleKey.X, "战斗手牌区转法力按键");
            EndTurnButton = config.Bind("Gamepad", "EndTurnButton", BattleKey.RT, "结束回合按键，不能与转法力相同");
            if (System.Array.IndexOf(BattleKeys, ManaButton.Value) < 0) ManaButton.Value = BattleKey.X;
            if (EndTurnButton.Value == ManaButton.Value || System.Array.IndexOf(BattleKeys, EndTurnButton.Value) < 0)
                EndTurnButton.Value = ManaButton.Value == BattleKey.RT ? BattleKey.X : BattleKey.RT;
            RequireHoldToConvertMana = config.Bind("Gamepad", "RequireHoldToConvertMana", false,
                "转法力需要长按 0.35 秒");
            RequireHoldToEndTurn = config.Bind("Gamepad", "RequireHoldToEndTurn", false,
                "结束回合需要长按 0.5 秒");

            EnableQuickSL = config.Bind("QuickSL", "EnableQuickSL", true,
                "启用快捷 SL (重开本场: F9 / 长按 LB+RB；重选地图节点: F8)");
            QuickSLKeyboardKey = config.Bind("QuickSL", "QuickSLKeyboardKey", KeyCode.F9,
                "键盘「快速 SL 重开本场」热键 (默认 F9)");
            QuickSLMapKeyboardKey = config.Bind("QuickSL", "QuickSLMapKeyboardKey", KeyCode.F8,
                "键盘「SL 并返回地图重选节点」热键 (默认 F8)");
            QuickSLGamepadHoldSeconds = config.Bind("QuickSL", "QuickSLGamepadHoldSeconds", 0.55f,
                "手柄长按 LB+RB 触发极速 SL 所需时间 (秒)");
            BypassSaveLoadCurse = config.Bind("QuickSL", "BypassSaveLoadCurse", false,
                "高难度下读档时是否跳过官方 SL 诅咒惩罚卡 (默认 false 保持原版规则)");

            EnableBackgroundMute = config.Bind("Audio", "EnableBackgroundMute", true,
                "游戏窗口切到后台失去焦点时自动静音 (含 FMOD 与 Unity 音频)");
            DisableBackgroundParallax = config.Bind("Visual", "DisableBackgroundParallax", true,
                "关闭背景与敌人随鼠标/指针产生的视差飘移晃动，让画面保持稳定");
        }
    }
}
