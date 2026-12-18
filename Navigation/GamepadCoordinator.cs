using System.Collections.Generic;
using Card;
using Combat;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using Loot;
using Relic;
using RollNumber;
using SmallGames;
using SmallGames.Fishing;
using TachiEDialogue;
using UI;
using UnityEngine;
using Utilities;
using Utilities.Audio;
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
        private bool _wasFocused = true;
        private bool _shownStartupToast;
        private int _lastScreenSignature = int.MinValue;
        private bool _wasLBHeld;
        private bool _lbRelicSelecting;
        private RelicHolder _lbRelicFocus;
        private float _lastErrorLogTime = -10f;

        private void Awake()
        {
            Instance = this;
            _lastMousePos = Input.mousePosition;
        }

        private void Update()
        {
            try
            {
                UpdateInternal();
            }
            catch (System.Exception ex)
            {
                if (Time.unscaledTime - _lastErrorLogTime > 3f)
                {
                    _lastErrorLogTime = Time.unscaledTime;
                    Plugin.Log?.LogError($"GamepadCoordinator.Update caught exception: {ex}");
                }
            }
        }

        private void UpdateInternal()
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

            // Clear stray tooltips/HUD frames automatically whenever ANY screen, overlay, or sub-scene transitions
            CheckScreenTransitionCleanup();

            // Sync mouse position cleanly when window regains focus so Alt-Tab never falsely drops gamepad mode
            bool focused = Application.isFocused;
            if (focused && !_wasFocused)
            {
                _lastMousePos = Input.mousePosition;
            }
            _wasFocused = focused;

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
            if (!_input.LBHeld)
            {
                if (_wasLBHeld)
                {
                    _wasLBHeld = false;
                    if (_lbRelicSelecting)
                    {
                        _lbRelicSelecting = false;
                        _lbRelicFocus = null;
                        GamepadTooltipHelper.Clear();
                        PromptHUD.Instance?.HideFocusFrame();
                    }
                    PromptHUD.Instance?.ResetInlineBadges();
                }
                return false;
            }

            _wasLBHeld = true;

            bool inGame = LevelLoader.Instance != null && LevelLoader.Instance.GetCurrentLevelMode() == LevelLoader.CurrentLevelMode.InGame;
            bool inRollNumber = RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode;
            bool inBattle = inGame && WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.InsideBattle;

            // Show contextual on-screen badges directly on corresponding UI elements (The One Dice, SL icons, Draw/Discard piles)
            PlaceLBContextualBadges(inGame, inBattle, inRollNumber);

            // In RollNumberMode, LB + D-Pad Left/Right pulls up hand cards to alter their numbers!
            if (inRollNumber && inBattle && _input.NavPulse.x != 0)
            {
                ShowContextLBOverlay();
                _rollNumberNav.PullHandCardStep(_input.NavPulse.x);
                return true;
            }

            if (!inGame || UIManager.Instance == null)
            {
                ShowContextLBOverlay();
                return true;
            }

            // While holding LB (outside RollNumberMode), Left Stick / D-Pad quickly selects top-left usable relics, and A activates!
            if (!inRollNumber && RelicManager.Instance != null && RelicManager.Instance.activatedRelics != null)
            {
                var usableRelics = new List<RelicHolder>();
                foreach (var r in RelicManager.Instance.activatedRelics)
                {
                    if (r != null && r.gameObject.activeInHierarchy)
                    {
                        usableRelics.Add(r);
                    }
                }

                if (usableRelics.Count > 0)
                {
                    if (_input.NavPulse != Vector2Int.zero)
                    {
                        if (!_lbRelicSelecting || _lbRelicFocus == null || !usableRelics.Contains(_lbRelicFocus))
                        {
                            _lbRelicSelecting = true;
                            _lbRelicFocus = usableRelics[0];
                            AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                        }
                        else
                        {
                            RelicHolder next = SpatialNavigator.FindNext(usableRelics, _lbRelicFocus, _input.NavPulse, r => SpatialNavigator.WorldToScreen(r.transform.position));
                            if ((next == null || next == _lbRelicFocus) && usableRelics.Count > 1)
                            {
                                int curIdx = usableRelics.IndexOf(_lbRelicFocus);
                                int step = _input.NavPulse.y != 0 ? -_input.NavPulse.y : _input.NavPulse.x;
                                next = usableRelics[(curIdx + step + usableRelics.Count) % usableRelics.Count];
                            }
                            if (next != null && next != _lbRelicFocus)
                            {
                                _lbRelicFocus = next;
                                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                            }
                        }
                    }

                    if (_lbRelicSelecting && _lbRelicFocus != null && usableRelics.Contains(_lbRelicFocus))
                    {
                        PromptHUD.Instance?.HideCardTopPrompts();
                        PromptHUD.Instance?.ShowFocusAtWorldPoint(_lbRelicFocus.transform.position, new Vector2(94f, 94f), XboxIcon.A);
                        GamepadTooltipHelper.Focus(_lbRelicFocus.GetTooltipTrigger());

                        ShowContextLBOverlay();

                        if (_input.ADown)
                        {
                            var chosen = _lbRelicFocus;
                            _lbRelicSelecting = false;
                            _lbRelicFocus = null;
                            PromptHUD.Instance?.HideFocusFrame();
                            BattleNavigator.TryActivateRelicSafely(chosen);
                            return true;
                        }
                    }
                    else if (_lbRelicSelecting)
                    {
                        _lbRelicSelecting = false;
                        _lbRelicFocus = null;
                        GamepadTooltipHelper.Clear();
                        PromptHUD.Instance?.HideFocusFrame();
                    }
                }
            }

            ShowContextLBOverlay();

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

            // LB + Y: Activate The One Dice (至尊骰) directly from anywhere in-game!
            if (_input.YDown)
            {
                _lbRelicSelecting = false;
                _lbRelicFocus = null;
                BattleNavigator.TryActivateTheOneDice();
                return true;
            }

            // LB + A: Collection / Rule Book (when not actively selecting a relic above)
            if (_input.ADown)
            {
                um.PlayerBookButton();
                return true;
            }

            // LB + View: Full Deck (single-press View already toggles Map!)
            if (_input.ViewDown)
            {
                um.PlayerDeckButton();
                return true;
            }

            // Consume all inputs while LB modifier is held so nothing leaks to battle cards
            return true;
        }

        private void PlaceLBContextualBadges(bool inGame, bool inBattle, bool inRollNumber)
        {
            var hud = PromptHUD.Instance;
            if (hud == null) return;

            hud.BeginInlineBadges();
            if (inGame)
            {
                // [Y] badge directly on The One Dice (ONLY while LB is held and not currently focused by relic cursor!)
                if (!inRollNumber && RelicManager.Instance != null)
                {
                    var (hasDice, holder) = RelicManager.Instance.HasCertainRelic("TheOneDice");
                    if (hasDice && holder != null && holder.gameObject.activeInHierarchy && !(_lbRelicSelecting && _lbRelicFocus == holder))
                    {
                        hud.PlaceInlineBadgeWorld(holder.transform.position, XboxIcon.Y, new Vector2(0f, 0f));
                    }
                }

                // [RB] and [LT] badges directly below the two top-bar Quick SL icons
                var slBattle = VanillaUIInjector.TopSLBattleButton;
                if (slBattle != null && slBattle.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeScreen(NonBattleNavigator.GetTransformScreenPos(slBattle.transform), XboxIcon.RB, new Vector2(0f, -38f));
                }
                var slMap = VanillaUIInjector.TopSLMapButton;
                if (slMap != null && slMap.activeInHierarchy)
                {
                    hud.PlaceInlineBadgeScreen(NonBattleNavigator.GetTransformScreenPos(slMap.transform), XboxIcon.LT, new Vector2(0f, -38f));
                }

                // [X] on Draw Pile and [B] on Discard Pile in battle
                if (inBattle && !inRollNumber && CardManager.Instance != null)
                {
                    var dp = ReflectionHelpers.GetDrawPile(CardManager.Instance);
                    if (dp != null && dp.gameObject.activeInHierarchy)
                    {
                        hud.PlaceInlineBadgeWorld(dp.transform.position, XboxIcon.X, new Vector2(0f, 38f));
                    }
                    var gp = ReflectionHelpers.GetDiscardPile(CardManager.Instance);
                    if (gp != null && gp.gameObject.activeInHierarchy)
                    {
                        hud.PlaceInlineBadgeWorld(gp.transform.position, XboxIcon.B, new Vector2(0f, 38f));
                    }
                }
            }
            hud.EndInlineBadges();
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
            else if (_lbRelicSelecting && _lbRelicFocus != null)
            {
                bool canUse = ReflectionHelpers.RelicCanBeActive(_lbRelicFocus);
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "选遗物:"),
                    new PromptEntry(XboxIcon.DPad, "切换左上宝物"),
                    new PromptEntry(XboxIcon.A, canUse ? "使用选中宝物" : "充能不足"),
                    new PromptEntry(XboxIcon.Y, "直开至尊骰")
                );
            }
            else if (inBattle)
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能:"),
                    new PromptEntry(XboxIcon.DPad, "选遗物(A用)"),
                    new PromptEntry(XboxIcon.Y, "至尊骰"),
                    new PromptEntry(XboxIcon.X, "抽牌堆"),
                    new PromptEntry(XboxIcon.B, "弃牌堆"),
                    new PromptEntry(XboxIcon.A, "图鉴"),
                    new PromptEntry(XboxIcon.View, "全牌库"),
                    new PromptEntry(XboxIcon.RB, "长按SL"),
                    new PromptEntry(XboxIcon.LT, "回地图"),
                    new PromptEntry(XboxIcon.Menu, "设置")
                );
            }
            else
            {
                PromptHUD.Instance?.ShowLBFunctionOverlay(
                    new PromptEntry(XboxIcon.LB, "功能:"),
                    new PromptEntry(XboxIcon.DPad, "选遗物(A用)"),
                    new PromptEntry(XboxIcon.Y, "至尊骰"),
                    new PromptEntry(XboxIcon.X, "全牌库"),
                    new PromptEntry(XboxIcon.A, "图鉴"),
                    new PromptEntry(XboxIcon.RB, "长按SL"),
                    new PromptEntry(XboxIcon.LT, "回地图"),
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

        private void CheckScreenTransitionCleanup()
        {
            int sig = 17;
            sig = sig * 31 + (LevelLoader.Instance != null ? (int)LevelLoader.Instance.GetCurrentLevelMode() : -1);
            sig = sig * 31 + (WorldManager.Instance != null ? (int)WorldManager.Instance.GetCampaignState() : -1);
            sig = sig * 31 + (UIManager.Instance != null ? (int)UIManager.Instance.GetUIShowingMenuState() : -1);
            sig = sig * 31 + (PickCardManager.Instance != null && PickCardManager.Instance.GetPickCardMode() ? 1 : 0);
            sig = sig * 31 + (RollNumberManager.Instance != null && RollNumberManager.Instance.isInChoosingNumberMode ? 1 : 0);
            sig = sig * 31 + (PauseMenu.Instance != null && PauseMenu.Instance.isPauseMenuShowing ? 1 : 0);

            var gm = GameManager.Instance;
            sig = sig * 31 + (gm != null && gm.storeScene != null && gm.storeScene.activeInHierarchy ? 1 : 0);
            sig = sig * 31 + (gm != null && gm.storyScene != null && gm.storyScene.activeInHierarchy ? 1 : 0);
            sig = sig * 31 + (WorldManager.Instance != null && WorldManager.Instance.restSceneManager != null && WorldManager.Instance.restSceneManager.gameObject.activeInHierarchy ? 1 : 0);

            // Also detect Loot sub-screen transitions (main list <-> cards <-> relics)
            var lm = LootManager.Instance;
            int lootSub = 0;
            if (lm != null && WorldManager.Instance != null && WorldManager.Instance.GetCampaignState() == CampaignState.Looting)
            {
                var lc = ReflectionHelpers.GetLootCards(lm);
                var lr = ReflectionHelpers.GetLootRelics(lm);
                if (lc != null && lc.Count > 0) lootSub = 1;
                else if (lr != null && lr.Count > 0) lootSub = 2;
            }
            sig = sig * 31 + lootSub;

            if (_lastScreenSignature != int.MinValue && sig != _lastScreenSignature)
            {
                GamepadTooltipHelper.ClearOnPageTransition();
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ResetInlineBadges();
            }
            _lastScreenSignature = sig;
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
            float thresh = 14f * Mathf.Max(1f, Screen.height / 1080f);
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
                    _wasLBHeld = false;
                    _lbRelicSelecting = false;
                    _lbRelicFocus = null;
                    GamepadTooltipHelper.ClearAllUnlocked();
                    PromptHUD.Instance?.SetPromptsVisible(false);
                }
            }
            _lastMousePos = curMouse;
        }
    }
}
