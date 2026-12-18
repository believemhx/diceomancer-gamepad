using Card;
using Combat;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using Loot;
using RollNumber;
using SmallGames;
using SmallGames.Fishing;
using TachiEDialogue;
using UI;
using UnityEngine;
using Utilities;
using World;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Central Xbox controller orchestrator.
    /// Switches smoothly between Mouse Mode, Native Gamepad Focus Mode, and Right-Stick Virtual Cursor Mode.
    /// </summary>
    public class GamepadCoordinator : MonoBehaviour
    {
        public static GamepadCoordinator Instance { get; private set; }

        public bool IsGamepadModeActive { get; private set; }
        public bool IsNativeFocusControlling => IsGamepadModeActive && (VirtualCursorModule.Instance == null || !VirtualCursorModule.Instance.IsVirtualCursorActive);
        public XboxInputState InputState => _input;

        private readonly XboxInputState _input = new XboxInputState();
        private readonly BattleNavigator _battleNav = new BattleNavigator();
        private readonly RollNumberNavigator _rollNumberNav = new RollNumberNavigator();
        private readonly PickCardNavigator _pickCardNav = new PickCardNavigator();
        private readonly MapNavigator _mapNav = new MapNavigator();
        private readonly NonBattleNavigator _nonBattleNav = new NonBattleNavigator();

        private Vector3 _lastMousePos;
        private bool _shownStartupToast;

        private void Awake()
        {
            Instance = this;
            _lastMousePos = Input.mousePosition;
        }

        private void Update()
        {
            if (!ModConfig.EnableGamepad.Value)
            {
                if (IsGamepadModeActive)
                {
                    IsGamepadModeActive = false;
                    PromptHUD.Instance?.SetPromptsVisible(false);
                }
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _input.Poll(dt);

            // Auto-activate gamepad mode on launch if an Xbox controller is already connected
            if (!_shownStartupToast && Time.unscaledTime > 1.5f)
            {
                _shownStartupToast = true;
                Plugin.Log?.LogInfo($"GamepadCoordinator startup check: Connected={_input.Connected}, Device={_input.ConnectedDeviceName}");

                if (_input.Connected)
                {
                    IsGamepadModeActive = true;
                    PromptHUD.Instance?.ShowToast("Xbox 手柄 Mod 已就绪（按住 LB 查看所有功能组合键）", 3.5f);
                }
                else
                {
                    PromptHUD.Instance?.ShowToast("手柄 Mod 已加载 (按 F10 打开设置)", 3.0f);
                }
            }

            // Open/Close Mod Settings with LB + Menu
            if (_input.Connected && _input.LBHeld && _input.MenuDown)
            {
                PromptHUD.Instance?.HideLBFunctionOverlay();
                ModSettingsMenu.Instance?.Toggle();
                return;
            }

            // Always update Quick SL hold combos (LB + Hold RB / LB + Hold LT)
            QuickSLModule.Instance?.UpdateGamepadHold(_input, dt);

            // Detect real user mouse movement to hand control back gracefully
            DetectMouseVsGamepadMode();

            // Mod Settings UI takes top priority when open
            if (ModSettingsMenu.Instance != null && ModSettingsMenu.Instance.IsOpen)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideLBFunctionOverlay();
                PromptHUD.Instance?.HideModeHintBanner();
                PromptHUD.Instance?.HideCardTopPrompts();
                if (_input.Connected && IsGamepadModeActive)
                {
                    PromptHUD.Instance?.SetPromptsVisible(true);
                    ModSettingsMenu.Instance.HandleGamepadInput(_input);
                }
                else
                {
                    PromptHUD.Instance?.SetPromptsVisible(false);
                }
                return;
            }

            if (!IsGamepadModeActive || !_input.Connected)
            {
                PromptHUD.Instance?.SetPromptsVisible(false);
                return;
            }

            PromptHUD.Instance?.SetPromptsVisible(true);

            // If holding Quick SL combo, keep LB overlay visible and suppress normal actions
            if (QuickSLModule.Instance != null && QuickSLModule.Instance.IsHoldingSLCombo)
            {
                ShowContextLBOverlay();
                return;
            }

            // LB Function Modifier Layer: holding LB reveals top cheat-sheet bar & handles all LB+Button combos!
            if (HandleLBFunctionLayer())
            {
                return;
            }
            PromptHUD.Instance?.HideLBFunctionOverlay();

            // Handle Right-Stick Virtual Cursor Mode seamlessly from ANY screen
            if (HandleVirtualCursor(dt))
            {
                return;
            }

            // Global Tooltip Lock (LS Click = LeftShift)
            if (_input.LSDown)
            {
                ReflectionHelpers.ToggleLockTooltip();
            }

            // Priority 0: 3D Dice roll skip / Dialogue / Active timing mini-games
            if (HandleModalQuickActions())
            {
                return;
            }

            // Priority 1: Pause Menu
            if (PauseMenu.Instance != null && PauseMenu.Instance.isPauseMenuShowing)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                _nonBattleNav.UpdatePauseMenu(_input);
                return;
            }

            // Priority 2: Main Menu Scene
            if (LevelLoader.Instance == null || LevelLoader.Instance.GetCurrentLevelMode() == LevelLoader.CurrentLevelMode.MainMenu)
            {
                PromptHUD.Instance?.HideModeHintBanner();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                var mainMenu = SceneObjectTracker.ActiveMainMenu;
                if (mainMenu != null && mainMenu.isActiveAndEnabled)
                {
                    if (_input.MenuDown && PauseMenu.Instance != null)
                    {
                        PauseMenu.Instance.ShowPauseMenu();
                        return;
                    }
                    _nonBattleNav.UpdateMainMenu(_input, mainMenu);
                }
                return;
            }

            // Global Menu button opens Pause Menu (except in PickCard where Menu can submit)
            bool inPickCard = PickCardManager.Instance != null && PickCardManager.Instance.GetPickCardMode();
            if (_input.MenuDown && !inPickCard && PauseMenu.Instance != null)
            {
                PauseMenu.Instance.ShowPauseMenu();
                return;
            }

            // Priority 3: Game Over Screen
            var gameOver = SceneObjectTracker.ActiveGameOver;
            if (gameOver != null && gameOver.gameObject.activeInHierarchy)
            {
                PromptHUD.Instance?.HideModeHintBanner();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                _nonBattleNav.UpdateGenericUGUI(_input, gameOver.transform, "结算页面");
                return;
            }

            // Priority 4: Roll / Alter Number Mode (Diceomancer signature mechanic!)
            if (RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.ResetInlineBadges();
                _rollNumberNav.Update(_input, dt);
                return;
            }
            PromptHUD.Instance?.HideModeHintBanner();

            // Priority 5: Pick Card Mode (discard/upgrade/remove/tutor)
            if (inPickCard)
            {
                PromptHUD.Instance?.ResetInlineBadges();
                _pickCardNav.Update(_input, dt);
                return;
            }
            _pickCardNav.Reset();

            // Priority 6: UIManager Overlay States (ShowCards / Map / Book / Tutorial)
            var uiState = UIManager.Instance != null ? UIManager.Instance.GetUIShowingMenuState() : UIShowingMenuState.NoUIShowing;
            if (uiState == UIShowingMenuState.ShowCards)
            {
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                _nonBattleNav.UpdateShowCards(_input, dt);
                return;
            }

            if (uiState == UIShowingMenuState.Map)
            {
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                _mapNav.Update(_input, dt);
                return;
            }

            if (uiState == UIShowingMenuState.Book)
            {
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                if (_input.BDown || _input.RBTap)
                {
                    UIManager.Instance.PlayerBookButton();
                    return;
                }
                if (_input.YDown)
                {
                    BattleNavigator.TryActivateTheOneDice();
                    return;
                }
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            if (uiState == UIShowingMenuState.Tutorial)
            {
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
                PromptHUD.Instance?.HideFocusFrame();
                if (_input.BDown)
                {
                    UIManager.Instance.StopShowingDecks();
                }
                return;
            }

            // Global View button toggles Map when not in PickCard/RollNumber
            if (_input.ViewDown && UIManager.Instance != null)
            {
                UIManager.Instance.MapButton();
                return;
            }

            // Priority 7: Campaign Gameplay States
            if (WorldManager.Instance != null)
            {
                CampaignState cState = WorldManager.Instance.GetCampaignState();
                switch (cState)
                {
                    case CampaignState.InsideBattle:
                        _battleNav.Update(_input, dt);
                        return;

                    case CampaignState.Looting:
                        PromptHUD.Instance?.HideCardTopPrompts();
                        PromptHUD.Instance?.ResetInlineBadges();
                        _nonBattleNav.UpdateLoot(_input);
                        return;

                    case CampaignState.Traveling:
                        PromptHUD.Instance?.HideCardTopPrompts();
                        PromptHUD.Instance?.ResetInlineBadges();
                        _mapNav.Update(_input, dt);
                        return;

                    case CampaignState.InsideNonBattleScene:
                        PromptHUD.Instance?.HideCardTopPrompts();
                        PromptHUD.Instance?.ResetInlineBadges();
                        UpdateNonBattleScene();
                        return;
                }
            }
        }

        private bool HandleLBFunctionLayer()
        {
            if (!_input.LBHeld) return false;

            ShowContextLBOverlay();

            bool inGame = LevelLoader.Instance != null && LevelLoader.Instance.GetCurrentLevelMode() == LevelLoader.CurrentLevelMode.InGame;
            bool inRollNumber = RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode;
            bool inBattle = WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;

            // In RollNumberMode, LB + D-Pad Left/Right pulls up hand cards to alter their numbers!
            if (inRollNumber && inBattle && _input.NavPulse.x != 0)
            {
                _rollNumberNav.PullHandCardStep(_input.NavPulse.x);
                return true;
            }

            if (!inGame || UIManager.Instance == null) return true;

            var um = UIManager.Instance;
            var cm = CardManager.Instance;

            // LB + X: Draw Pile (in battle) or Full Deck (outside battle)
            if (_input.XDown)
            {
                if (inBattle && cm != null)
                {
                    BattleNavigator.OpenDrawPile(cm, um);
                }
                else
                {
                    um.PlayerDeckButton();
                }
                return true;
            }

            // LB + B: Discard Pile (in battle)
            if (_input.BDown)
            {
                if (inBattle && cm != null)
                {
                    BattleNavigator.OpenDiscardPile(cm, um);
                }
                else if (um.GetUIShowingMenuState() != UIShowingMenuState.NoUIShowing)
                {
                    um.StopShowingDecks();
                }
                return true;
            }

            // LB + Y: Full Deck
            if (_input.YDown)
            {
                um.PlayerDeckButton();
                return true;
            }

            // LB + A: Collection / Rule Book
            if (_input.ADown)
            {
                um.PlayerBookButton();
                return true;
            }

            // LB + View: Map toggle
            if (_input.ViewDown)
            {
                um.MapButton();
                return true;
            }

            // Consume all inputs while LB modifier is held so nothing leaks to battle cards
            return true;
        }

        private void ShowContextLBOverlay()
        {
            bool inGame = LevelLoader.Instance != null && LevelLoader.Instance.GetCurrentLevelMode() == LevelLoader.CurrentLevelMode.InGame;
            bool inBattle = inGame && WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;
            bool inRollNumber = RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode;

            if (!inGame)
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能键:"),
                    new PromptEntry(XboxIcon.Menu, "Mod设置")
                );
            }
            else if (inRollNumber && inBattle)
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能键:"),
                    new PromptEntry(XboxIcon.DPadLR, "拉起手牌改数"),
                    new PromptEntry(XboxIcon.RB, "长按重开本场SL"),
                    new PromptEntry(XboxIcon.LT, "长按回地图SL"),
                    new PromptEntry(XboxIcon.Menu, "Mod设置")
                );
            }
            else if (inBattle)
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能:"),
                    new PromptEntry(XboxIcon.X, "抽牌堆"),
                    new PromptEntry(XboxIcon.B, "弃牌堆"),
                    new PromptEntry(XboxIcon.Y, "全牌库"),
                    new PromptEntry(XboxIcon.A, "图鉴"),
                    new PromptEntry(XboxIcon.RB, "长按重开SL"),
                    new PromptEntry(XboxIcon.LT, "长按回地图"),
                    new PromptEntry(XboxIcon.Menu, "设置")
                );
            }
            else
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能:"),
                    new PromptEntry(XboxIcon.Y, "全牌库"),
                    new PromptEntry(XboxIcon.A, "图鉴"),
                    new PromptEntry(XboxIcon.View, "大地图"),
                    new PromptEntry(XboxIcon.RB, "长按重开SL"),
                    new PromptEntry(XboxIcon.LT, "长按回地图"),
                    new PromptEntry(XboxIcon.Menu, "设置")
                );
            }
        }

        private void UpdateNonBattleScene()
        {
            var gm = GameManager.Instance;
            var wm = WorldManager.Instance;

            if (gm != null && gm.storeScene != null && gm.storeScene.activeInHierarchy)
            {
                _nonBattleNav.UpdateStore(_input);
                return;
            }

            if (gm != null && gm.storyScene != null && gm.storyScene.activeInHierarchy)
            {
                _nonBattleNav.UpdateStory(_input);
                return;
            }

            if (wm != null && wm.restSceneManager != null && wm.restSceneManager.gameObject.activeInHierarchy)
            {
                _nonBattleNav.UpdateRest(_input, wm.restSceneManager);
                return;
            }

            // WorldBetween / SmallGame / CareerUpgrade: smoothly guide player with Right-Stick cursor & A-drag!
            if (_input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.RS, "移动指针/拖拽"),
                new PromptEntry(XboxIcon.A, "左键点击/按住拖拽"),
                new PromptEntry(XboxIcon.LT, "右键"),
                new PromptEntry(XboxIcon.View, "地图"),
                new PromptEntry(XboxIcon.Menu, "菜单")
            );
        }

        private bool HandleModalQuickActions()
        {
            // 3D Dice skip animation with A
            if (_input.ADown && ReflectionHelpers.TrySkip3DDiceResult())
            {
                return true;
            }

            // Visual novel / TachiE dialogue advance with A
            var dialogue = SceneObjectTracker.ActiveDialogue;
            if (dialogue != null && dialogue.gameObject.activeInHierarchy)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.A, "继续对话")
                );
                if (_input.ADown)
                {
                    ReflectionHelpers.TryAdvanceDialogue(dialogue);
                }
                return true;
            }

            // Fishing mini-game pull with A
            var fishingRod = SceneObjectTracker.ActiveFishingRod;
            if (fishingRod != null && fishingRod.gameObject.activeInHierarchy)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.A, "拉杆钓鱼"),
                    new PromptEntry(XboxIcon.RS, "虚拟指针")
                );
                if (_input.ADown && ReflectionHelpers.TryTriggerFishingClick(fishingRod))
                {
                    return true;
                }
            }

            // Timing Circle Judge mini-game with A
            var circleJudge = SceneObjectTracker.ActiveCircleJudge;
            if (circleJudge != null && circleJudge.gameObject.activeInHierarchy)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.A, "时机判定")
                );
                if (_input.ADown && ReflectionHelpers.TryTriggerCircleJudge(circleJudge))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HandleVirtualCursor(float dt)
        {
            var vc = VirtualCursorModule.Instance;
            if (vc == null) return false;

            // Moving Right Stick activates Virtual Cursor Mode
            if (_input.RightStick != Vector2.zero)
            {
                vc.MoveByStick(_input.RightStick, dt);
            }

            // Clicking RS centers the virtual cursor
            if (_input.RSDown)
            {
                vc.SetVirtualCursorActive(true);
                vc.CenterCursor();
            }

            if (!vc.IsVirtualCursorActive)
            {
                PromptHUD.Instance?.SetVirtualCursorVisible(false, Vector2.zero);
                return false;
            }

            // Pressing D-Pad or Left Stick returns cleanly to Native Focus Mode
            if (_input.NavPulse != Vector2Int.zero)
            {
                vc.SetVirtualCursorActive(false);
                PromptHUD.Instance?.SetVirtualCursorVisible(false, Vector2.zero);
                return false;
            }

            // Left click / drag with A or RT
            bool leftDown = _input.AHeld || _input.RTHeld;
            vc.SetLeftButton(leftDown);

            // Right click with LT or X
            bool rightDown = _input.LTHeld;
            vc.SetRightButton(rightDown);

            // B exits virtual cursor mode back to native focus
            if (_input.BDown)
            {
                vc.SetVirtualCursorActive(false);
                PromptHUD.Instance?.SetVirtualCursorVisible(false, Vector2.zero);
                return true;
            }

            GamepadTooltipHelper.Clear();
            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.ResetInlineBadges();
            PromptHUD.Instance?.SetVirtualCursorVisible(true, Input.mousePosition);
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.RS, "移动指针"),
                new PromptEntry(XboxIcon.A, "左键/按住拖拽"),
                new PromptEntry(XboxIcon.LT, "右键"),
                new PromptEntry(XboxIcon.DPad, "切回焦点模式"),
                new PromptEntry(XboxIcon.B, "退出指针")
            );
            return true;
        }

        private void DetectMouseVsGamepadMode()
        {
            if (_input.AnyActivityThisFrame)
            {
                if (!IsGamepadModeActive)
                {
                    IsGamepadModeActive = true;
                    _lastMousePos = Input.mousePosition;
                }
                return;
            }

            // Check if the user moved the physical mouse (DPI-scaled threshold so 4K desk jitter won't kick out of gamepad mode)
            Vector3 curMouse = Input.mousePosition;
            bool synthetic = VirtualCursorModule.Instance != null && VirtualCursorModule.Instance.WasMovedSyntheticallyRecently;
            float thresh = 7f * Mathf.Max(1f, Screen.height / 1080f);
            if (!synthetic && (curMouse - _lastMousePos).sqrMagnitude > thresh * thresh)
            {
                if (IsGamepadModeActive)
                {
                    IsGamepadModeActive = false;
                    VirtualCursorModule.Instance?.SetVirtualCursorActive(false);
                    _battleNav.Reset();
                    _rollNumberNav.Reset();
                    _pickCardNav.Reset();
                    _nonBattleNav.Reset();
                    GamepadTooltipHelper.ClearAllUnlocked();
                    PromptHUD.Instance?.SetPromptsVisible(false);
                }
            }
            _lastMousePos = curMouse;
        }
    }
}
