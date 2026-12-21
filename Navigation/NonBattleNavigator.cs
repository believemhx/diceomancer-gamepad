using System;
using System.Collections.Generic;
using System.Linq;
using Card;
using Combat;
using Command;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using Loot;
using Relic;
using Rest;
using Store;
using Story;
using UI;
using UI.Buttons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Utilities;
using Utilities.Audio;
using World;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Handles all non-battle screens natively with Xbox controller:
    /// MainMenu, PauseMenu, Loot, Store, Rest, Story, ShowCards (Deck Viewer), GameOver,
    /// and a generic UGUI Selectable fallback for popups/settings.
    /// </summary>
    public class NonBattleNavigator
    {
        private int _mainMenuIdx;
        private MainMenuButton _lastMainMenuSelected;
        private int _lootIdx;
        private Button _hoveredChoiceButton;
        private Component _choiceGroup;
        private bool _choiceReady;
        private Component _pendingReward;
        private float _rewardDeadline;
        private int _rewardFrame;

        private int _storyIdx;
        private int _storyFrame;
        private int _restIdx;
        private RestOptionBase _lastHoveredRest;
        private StoreEntry _focusedStoreItem;
        private Selectable _focusedSelectable;
        private bool _sliderEditMode;
        private float _sliderRepeatTimer;
        private Transform _cachedSelectableRoot;
        private float _selectableCacheTime;
        private readonly List<Selectable> _cachedSelectables = new List<Selectable>();
        private GameObject _cachedStoreScene;
        private Button _cachedStoreLeaveBtn;

        private static readonly System.Reflection.FieldInfo AbandonConfirm = HarmonyLib.AccessTools.Field(typeof(AbandonRunPanel), "confirmButton");
        private static readonly System.Reflection.FieldInfo PmExitGameCardField = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "exitGameCard");
        private static readonly System.Reflection.FieldInfo PmAbandonRunCardField = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "abandonRunCard");
        private static readonly System.Reflection.FieldInfo PmBackToMainMenuBtnField = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "backToMainMenuButton");
        private static readonly System.Reflection.FieldInfo CardCenterPanelField = HarmonyLib.AccessTools.Field(typeof(SettingCardWhichCanCenter), "panel");

        private class StoreEntry
        {
            public GameObject Target;
            public Vector3 WorldPos;
            public Vector2 FrameSize;
            public Action OnSelect;
            public Action OnHover;
        }

        public void Reset()
        {
            GamepadTooltipHelper.Clear();
            ClearRestHover();
            _focusedStoreItem = null;
            _focusedSelectable = null;
            _sliderEditMode = false;
            _sliderRepeatTimer = 0f;
        }

        private void ClearRestHover()
        {
            if (_lastHoveredRest != null)
            {
                var ped = new PointerEventData(EventSystem.current);
                _lastHoveredRest.OnPointerExit(ped);
                _lastHoveredRest = null;
            }
        }

        // ==================== MAIN MENU ====================
        public void UpdateMainMenu(XboxInputState input, MainMenu mainMenu)
        {
            // Check if a popup panel (NewGamePanel or AbandonRunPanel) is active on top of MainMenu
            var newGamePanel = ReflectionHelpers.GetNewGamePanel(mainMenu);
            if (newGamePanel != null && newGamePanel.gameObject.activeInHierarchy)
            {
                var back = PanelNavigator.FindButton(newGamePanel, "HidePanel");
                PromptHUD.Instance?.BeginInlineBadges();
                PromptHUD.Instance?.PlaceInlineBadgeOnTransform(back != null ? back.transform : newGamePanel.transform, XboxIcon.B, BadgeAnchor.BottomRight, -4f);
                PromptHUD.Instance?.EndInlineBadges();
                UpdateGenericUGUI(input, newGamePanel.transform, newGamePanel.HidePanel, allowYConfirmFocused: true);
                return;
            }

            var abandonPanel = ReflectionHelpers.GetAbandonPanel(mainMenu);
            if (abandonPanel != null && abandonPanel.gameObject.activeInHierarchy)
            {
                var yes = AbandonConfirm?.GetValue(abandonPanel) as Button;
                var no = PanelNavigator.FindButton(abandonPanel, "HidePanel");
                if (no == null)
                {
                    foreach (var other in abandonPanel.GetComponentsInChildren<Button>())
                        if (other != yes) { no = other; break; }
                }
                var panelHud = PromptHUD.Instance;
                panelHud?.HideFocusFrame();
                panelHud?.BeginInlineBadges();
                if (yes != null) panelHud?.PlaceInlineBadgeOnTransform(yes.transform, XboxIcon.Y);
                if (no != null) panelHud?.PlaceInlineBadgeOnTransform(no.transform, XboxIcon.B);
                panelHud?.EndInlineBadges();
                if (input.BDown) abandonPanel.HidePanel();
                else if (input.YDown) PanelNavigator.Click(yes);
                return;
            }

            var rawButtons = ReflectionHelpers.GetMainMenuButtons(mainMenu);
            var buttons = new List<MainMenuButton>();
            if (rawButtons != null)
            {
                foreach (var b in rawButtons)
                {
                    if (b != null && b.gameObject.activeInHierarchy && b.interactable)
                        buttons.Add(b);
                }
            }
            if (buttons.Count == 0)
            {
                buttons = UnityEngine.Object.FindObjectsOfType<MainMenuButton>()
                    .Where(b => b != null && b.gameObject.activeInHierarchy && b.interactable)
                    .OrderByDescending(b => b.transform.position.y)
                    .ToList();
            }

            if (buttons.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            buttons = buttons.OrderByDescending(b => b.transform.position.y).ToList();

            if (input.NavPulse.y != 0)
            {
                int delta = input.NavPulse.y > 0 ? -1 : 1;
                int prev = Mathf.Clamp(_mainMenuIdx, 0, buttons.Count - 1);
                buttons[prev].Deselect();
                _mainMenuIdx = (prev + delta + buttons.Count) % buttons.Count;
                buttons[_mainMenuIdx].Select();
            }
            else
            {
                _mainMenuIdx = Mathf.Clamp(_mainMenuIdx, 0, buttons.Count - 1);
            }

            MainMenuButton current = buttons[_mainMenuIdx];
            if (_lastMainMenuSelected != current)
            {
                _lastMainMenuSelected?.Deselect();
                current.Select();
                _lastMainMenuSelected = current;
            }
            // MainMenuButton already renders a vivid vanilla orange selection highlight — no yellow focus box needed!
            var hud = PromptHUD.Instance;
            hud?.HideFocusFrame();
            hud?.BeginInlineBadges();
            hud?.PlaceMenuBadge(current.transform, current.GetComponentInChildren<TMPro.TextMeshProUGUI>());
            hud?.EndInlineBadges();

            if (input.ADown || input.YDown)
            {
                current.OnClick();
            }
        }

        // ==================== PAUSE MENU ====================
        public void UpdatePauseMenu(XboxInputState input)
        {
            var pm = PauseMenu.Instance;
            if (pm == null || !pm.isPauseMenuShowing) return;

            if (input.MenuDown)
            {
                input.ConsumeMenuHold();
                _sliderEditMode = false;
                pm.Resume();
                return;
            }

            // Detect whether ExitGame (回主菜单/退出游戏) or AbandonRun (放弃此局) confirmation card is centered
            SettingCardWhichCanCenter activeSubCard = GetActivePauseSubCard(pm);
            var hud = PromptHUD.Instance;
            hud?.HideModeHintBanner();

            if (activeSubCard != null)
            {
                _sliderEditMode = false;

                Button primaryConfirmBtn, cancelBtn;
                bool abandoning = activeSubCard == PmAbandonRunCardField?.GetValue(pm) as SettingCardWhichCanCenter;
                if (abandoning)
                {
                    hud?.HideFocusFrame();
                    primaryConfirmBtn = PanelNavigator.FindButton(activeSubCard, "OnAbandonRunClick");
                    cancelBtn = PanelNavigator.FindButton(activeSubCard, "CancelAbandonRun");
                }
                else
                {
                    primaryConfirmBtn = FindPauseSubCardConfirmButton(pm, activeSubCard);
                    cancelBtn = FindPauseSubCardCancelButton(activeSubCard);
                }

                // Place [Y] and [B] tightly on BottomRight corner of Confirm / Cancel buttons on the card!
                hud?.BeginInlineBadges();
                if (primaryConfirmBtn != null && primaryConfirmBtn.gameObject.activeInHierarchy && primaryConfirmBtn.interactable)
                {
                    hud?.PlaceInlineBadgeOnTransform(primaryConfirmBtn.transform, XboxIcon.Y, BadgeAnchor.BottomLeft, 0f);
                }
                if (cancelBtn != null && cancelBtn.gameObject.activeInHierarchy && cancelBtn.interactable)
                {
                    hud?.PlaceInlineBadgeOnTransform(cancelBtn.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
                }
                hud?.EndInlineBadges();

                if (input.BDown)
                {
                    TryCancelPauseSubCard(pm);
                    _selectableCacheTime = -1f;
                    _focusedSelectable = null;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    return;
                }

                // Y directly confirms the primary action on the confirmation card (Y -> Y = instant Back to Main Menu!)
                if (input.YDown && primaryConfirmBtn != null && primaryConfirmBtn.IsActive() && primaryConfirmBtn.IsInteractable())
                {
                    primaryConfirmBtn.onClick.Invoke();
                    _selectableCacheTime = -1f;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    return;
                }

                if (abandoning) return;
                // Default focus directly onto the primary confirm button (e.g. 回主菜单) inside the centered card
                if (_cachedSelectableRoot != activeSubCard.transform)
                {
                    if (primaryConfirmBtn != null && primaryConfirmBtn.IsActive() && primaryConfirmBtn.IsInteractable())
                    {
                        _focusedSelectable = primaryConfirmBtn;
                    }
                    else
                    {
                        _focusedSelectable = null;
                    }
                }

                UpdateGenericUGUI(input, activeSubCard.transform, null);
                return;
            }

            var abandon = PmAbandonRunCardField?.GetValue(pm) as SettingCardWhichCanCenter;
            bool canAbandon = !pm.isInMainMenu && abandon != null && abandon.gameObject.activeInHierarchy;
            if (canAbandon && input.RBTap)
            {
                _sliderEditMode = false;
                _focusedSelectable = null;
                pm.CenterAbandonRun();
                return;
            }

            // Quick shortcuts on main PauseMenu:
            // Y = Instantly pop up「回主菜单 / 退出游戏」confirmation card (Y -> Y = 2-tap Back to Main Menu!)
            if (!pm.isInMainMenu && input.YDown)
            {
                _sliderEditMode = false;
                pm.CenterExitGameCard();
                _selectableCacheTime = -1f;
                _focusedSelectable = null;
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                return;
            }

            // X = Instantly open Mod Settings without hunting for the bottom-left gamepad icon
            if (input.XDown)
            {
                _sliderEditMode = false;
                ModSettingsMenu.Instance?.Open();
                return;
            }

            if (input.BDown)
            {
                if (_sliderEditMode)
                {
                    _sliderEditMode = false;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    return;
                }
                pm.Resume();
                return;
            }

            UpdateGenericUGUI(input, pm.transform, null);

            // Place crisp inline badges tightly on BottomRight corner of PauseMenu functional buttons!
            hud?.BeginInlineBadges();
            if (!pm.isInMainMenu)
            {
                if (canAbandon)
                {
                    var open = PanelNavigator.FindButton(abandon, "CenterAbandonRun");
                    hud?.PlaceInlineBadgeOnTransform(open != null ? open.transform : abandon.transform, XboxIcon.RB);
                }
                Button exitCardBtn = ReflectionHelpers.GetPauseExitCardButton(pm);
                if (exitCardBtn != null && exitCardBtn.gameObject.activeInHierarchy && exitCardBtn.interactable)
                {
                    hud?.PlaceInlineBadgeOnTransform(exitCardBtn.transform, XboxIcon.Y, BadgeAnchor.BottomLeft, 0f);
                }
            }
            var modBtnObj = VanillaUIInjector.PauseGamepadButtonObject;
            if (modBtnObj != null && modBtnObj.activeInHierarchy)
            {
                hud?.PlaceInlineBadgeOnTransform(modBtnObj.transform, XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
            }
            if (_focusedSelectable is Slider slider && slider.gameObject.activeInHierarchy)
            {
                hud?.PlaceInlineBadgeOnTransform(slider.transform, XboxIcon.LT, BadgeAnchor.Left, 8f);
                hud?.PlaceInlineBadgeOnTransform(slider.transform, XboxIcon.RT, BadgeAnchor.Right, 8f);
            }
            hud?.EndInlineBadges();
        }

        private static Button FindPauseSubCardConfirmButton(PauseMenu pm, SettingCardWhichCanCenter subCard)
        {
            if (pm == null || subCard == null) return null;
            var backBtn = PmBackToMainMenuBtnField?.GetValue(pm) as Button;
            if (backBtn != null && backBtn.transform.IsChildOf(subCard.transform))
            {
                return backBtn;
            }
            var buttons = subCard.GetComponentsInChildren<Button>(false);
            foreach (var btn in buttons)
            {
                if (btn == null) continue;
                int count = btn.onClick.GetPersistentEventCount();
                for (int i = 0; i < count; i++)
                {
                    string m = btn.onClick.GetPersistentMethodName(i);
                    if (!string.IsNullOrEmpty(m) && (m.Contains("Abandon") || m.Contains("BackToMainMenu")) && !m.Contains("Cancel"))
                    {
                        return btn;
                    }
                }
            }
            return null;
        }

        private static Button FindPauseSubCardCancelButton(SettingCardWhichCanCenter subCard)
        {
            if (subCard == null) return null;
            var buttons = subCard.GetComponentsInChildren<Button>(false);
            foreach (var btn in buttons)
            {
                if (btn == null) continue;
                int count = btn.onClick.GetPersistentEventCount();
                for (int i = 0; i < count; i++)
                {
                    string m = btn.onClick.GetPersistentMethodName(i);
                    if (!string.IsNullOrEmpty(m) && m.Contains("Cancel"))
                    {
                        return btn;
                    }
                }
            }
            return null;
        }

        private static SettingCardWhichCanCenter GetActivePauseSubCard(PauseMenu pm)
        {
            var exitCard = PmExitGameCardField?.GetValue(pm) as SettingCardWhichCanCenter;
            if (exitCard != null && CardCenterPanelField?.GetValue(exitCard) is Image exitPanel && exitPanel != null && exitPanel.gameObject.activeInHierarchy)
            {
                return exitCard;
            }
            var abandonCard = PmAbandonRunCardField?.GetValue(pm) as SettingCardWhichCanCenter;
            if (abandonCard != null && CardCenterPanelField?.GetValue(abandonCard) is Image abandonPanel && abandonPanel != null && abandonPanel.gameObject.activeInHierarchy)
            {
                return abandonCard;
            }
            return null;
        }

        private static bool TryCancelPauseSubCard(PauseMenu pm)
        {
            var exitCard = PmExitGameCardField?.GetValue(pm) as SettingCardWhichCanCenter;
            var abandonCard = PmAbandonRunCardField?.GetValue(pm) as SettingCardWhichCanCenter;

            if (exitCard != null && CardCenterPanelField?.GetValue(exitCard) is Image exitPanel && exitPanel != null && exitPanel.gameObject.activeInHierarchy)
            {
                pm.CancelQuit();
                return true;
            }
            if (abandonCard != null && CardCenterPanelField?.GetValue(abandonCard) is Image abandonPanel && abandonPanel != null && abandonPanel.gameObject.activeInHierarchy)
            {
                pm.CancelAbandonRun();
                return true;
            }
            return false;
        }

        // ==================== SHOW CARDS (DECK VIEWER) ====================
        private bool _closeDeckPending;
        private readonly List<CardBase> _deckCards = new();
        private CardBase _deckFocus;

        public bool DeckClosePending => _closeDeckPending;
        public void ResetDeckClose()
        {
            _closeDeckPending = false;
            _deckFocus = null;
            _deckCards.Clear();
        }

        public void UpdateShowCards(XboxInputState input, float dt)
        {
            var um = UIManager.Instance;
            var cm = CardManager.Instance;
            if (um == null) return;

            // TryToSendChangeUiCommand drops requests while the opening command is busy.
            _closeDeckPending |= input.BDown || input.RBTap || input.ViewTap;
            if (_closeDeckPending)
            {
                var handler = PlayerCommandHandler.Instance;
                if (handler != null && !handler.GetIsCommandBusy())
                {
                    _closeDeckPending = false;
                    um.StopShowingDecks();
                }
                return;
            }
            if (cm == null) return;

            _deckCards.Clear();
            if (cm.CardsInDisplaying != null)
                foreach (var entry in cm.CardsInDisplaying)
                    if (entry.Item1 != null && entry.Item1.gameObject.activeInHierarchy) _deckCards.Add(entry.Item1);

            bool scroll = um.HasScrollBar();
            if (scroll && (input.LTHeld || input.RTHeld))
            {
                ReflectionHelpers.CardManagerScrollCards(cm, (input.RTHeld ? dt : -dt) * 4f);
                _deckFocus = null;
            }
            else if (_deckCards.Count > 0)
            {
                if (_deckFocus == null || !_deckCards.Contains(_deckFocus))
                    _deckFocus = SpatialNavigator.FindClosestToCenter(_deckCards, c => SpatialNavigator.WorldToScreen(c.transform.position));
                if (input.NavPulse != Vector2Int.zero)
                    _deckFocus = SpatialNavigator.FindNext(_deckCards, _deckFocus, input.NavPulse,
                        c => SpatialNavigator.WorldToScreen(c.transform.position)) ?? _deckFocus;
                var pos = _deckFocus.transform.position;
                float y = SpatialNavigator.WorldToScreen(pos).y / Screen.height;
                if (scroll && (y < 0.18f || y > 0.82f))
                    ReflectionHelpers.CardManagerScrollCards(cm, Mathf.Clamp(0.5f - y, -1f, 1f) * dt * 8f);
                PromptHUD.Instance?.ShowFocusAtWorldBounds(_deckFocus.GetTooltipOwnerBounds(), pos, new Vector2(195, 270), null);
                GamepadTooltipHelper.Focus(_deckFocus.GetTooltipTrigger());
            }
            else
            {
                _deckFocus = null;
                if (scroll && input.NavPulse.y != 0)
                    ReflectionHelpers.CardManagerScrollCards(cm, -input.NavPulse.y * 0.45f);
            }
            if (_deckFocus == null)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
            }
            PromptHUD.Instance?.BeginInlineBadges();
            var backBtn = ReflectionHelpers.GetUIManagerBackButton(um);
            if (backBtn != null && backBtn.activeInHierarchy)
            {
                PromptHUD.Instance?.PlaceInlineBadgeOnTransform(backBtn.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
            }
            PromptHUD.Instance?.EndInlineBadges();
        }

        // ==================== LOOT ====================
        // Unity Submit and the mod can see the same A press in either order.
        // Require a released frame with visible choices before accepting a new press.
        private bool ConfirmLootChoice(XboxInputState input, Component group, bool busy)
        {
            _rewardFrame = Time.frameCount;
            _pendingReward = null;
            if (_choiceGroup != group)
            {
                _choiceGroup = group;
                _choiceReady = false;
            }
            if (!input.AHeld && !input.ADown) _choiceReady = true;
            if (!_choiceReady || !input.ADown || input.BDown || input.YDown) return false;
            _choiceReady = false;
            if (busy) PromptHUD.Instance?.ShowToast("奖励尚未就绪，请再按 A", 1f);
            return !busy;
        }

        private void HoverChoiceButton(Button button)
        {
            if (_hoveredChoiceButton == button) return;
            var events = EventSystem.current;
            if (events != null)
            {
                var data = new PointerEventData(events);
                if (_hoveredChoiceButton != null) _hoveredChoiceButton.OnPointerExit(data);
                if (button != null) button.OnPointerEnter(data);
            }
            _hoveredChoiceButton = button;
        }

        // An opening transition may reject clicks. Keep one press for this exact
        // item only, and discard it on navigation, cancel or leaving the screen.
        private bool AcceptReward(XboxInputState input, Component item, bool busy)
        {
            _rewardFrame = Time.frameCount;
            if (_pendingReward != item || input.NavPulse != Vector2Int.zero || input.BDown || input.YDown)
                _pendingReward = null;
            if (input.ADown && !input.BDown && !input.YDown)
            {
                _pendingReward = item;
                _rewardDeadline = Time.unscaledTime + 0.65f;
            }
            if (_pendingReward == null) return false;
            if (Time.unscaledTime > _rewardDeadline)
            {
                _pendingReward = null;
                PromptHUD.Instance?.ShowToast("奖励尚未就绪，请再按 A", 1f);
                return false;
            }
            if (busy) return false;
            _pendingReward = null;
            return true;
        }

        public void EndFrame()
        {
            if (_rewardFrame == Time.frameCount) return;
            _pendingReward = null;
            _choiceGroup = null;
            if (_storyFrame != Time.frameCount) HoverChoiceButton(null);
        }

        public void UpdateLoot(XboxInputState input)
        {
            var lm = LootManager.Instance;
            if (lm == null) return;

            var hud = PromptHUD.Instance;
            hud?.HideModeHintBanner();
            hud?.BeginInlineBadges();

            var lootCards = ReflectionHelpers.GetLootCards(lm);
            bool busy = PlayerCommandHandler.Instance == null || PlayerCommandHandler.Instance.GetIsCommandBusy();

            // Place crisp inline badges tightly on BottomRight corner of Skip (不拿走人 -> Y) and Back (返回 -> B)!
            GameObject skipBtn = ReflectionHelpers.GetLootSkipButton(lm);
            bool skipActive = skipBtn != null && skipBtn.activeInHierarchy;
            if (skipActive)
            {
                hud?.PlaceInlineBadgeOnTransform(skipBtn.transform, XboxIcon.Y, BadgeAnchor.BottomLeft, 0f);
            }
            GameObject backBtn = ReflectionHelpers.GetLootBackButton(lm);
            if (backBtn != null && backBtn.activeInHierarchy)
            {
                hud?.PlaceInlineBadgeOnTransform(backBtn.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
            }

            var lootRelics = ReflectionHelpers.GetLootRelics(lm);

            // A highlighted Submit target could activate independently of our input.
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null)
                events.SetSelectedGameObject(null);
            if (lootCards?.Count > 0 || lootRelics?.Count > 0)
                HoverChoiceButton(null);
            else
                _choiceGroup = null;

            // Sub-screen 1: Picking from Loot Cards
            if (lootCards != null && lootCards.Count > 0)
            {
                var cards = lootCards.Where(c => c != null && c.gameObject.activeInHierarchy && c.GetCardOwnerShip() == OwnerShip.Loot).OrderBy(c => c.transform.position.x).ToList();
                if (cards.Count > 0)
                {
                    if (input.NavPulse.x != 0)
                    {
                        _lootIdx = (_lootIdx + input.NavPulse.x + cards.Count) % cards.Count;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                    }
                    _lootIdx = Mathf.Clamp(_lootIdx, 0, cards.Count - 1);

                    CardBase card = cards[_lootIdx];
                    if (input.RBHeld) input.ConsumeRBTap();
                    hud?.PlaceInlineBadgeOnWorldBounds(card.GetTooltipOwnerBounds(), XboxIcon.RB, BadgeAnchor.TopRight);
                    hud?.EndInlineBadges();
                    hud?.ShowFocusAtWorldBounds(card.GetTooltipOwnerBounds(), card.transform.position, new Vector2(205f, 285f), XboxIcon.A);

                    if (ConfirmLootChoice(input, lootCards[0], busy))
                    {
                        CardUpgradePreview.Clear();
                        GamepadTooltipHelper.ClearOnPageTransition();
                        if (ReflectionHelpers.TryClickLootCard(card))
                        {
                            _lootIdx = 0;
                            hud?.HideFocusFrame();
                            hud?.ResetInlineBadges();
                            hud?.ShowToast("已加入牌库", 0.8f);
                        }
                        else
                        {
                            Plugin.Log?.LogWarning($"Loot click rejected: owner={card.GetCardOwnerShip()}, count={cards.Count}");
                            hud?.ShowToast("未能领取这张牌，请重试", 1f);
                        }
                        return;
                    }
                    CardUpgradePreview.Focus(card, input.RBHeld);
                }
                else
                {
                    hud?.EndInlineBadges();
                }

                if (!busy && input.BDown)
                {
                    GamepadTooltipHelper.ClearOnPageTransition();
                    lm.BackFromOptionButtonClicked();
                    _lootIdx = 0;
                }
                else if (!busy && skipActive && input.YDown)
                {
                    GamepadTooltipHelper.ClearOnPageTransition();
                    lm.SkipLoot();
                }
                return;
            }

            // Sub-screen 2: Picking from Loot Relics
            if (lootRelics != null && lootRelics.Count > 0)
            {
                var relics = lootRelics.Where(r => r != null && r.gameObject.activeInHierarchy && r.relicHolder != null).OrderBy(r => r.transform.position.x).ToList();
                if (relics.Count > 0)
                {
                    if (input.NavPulse.x != 0)
                    {
                        _lootIdx = (_lootIdx + input.NavPulse.x + relics.Count) % relics.Count;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                    }
                    _lootIdx = Mathf.Clamp(_lootIdx, 0, relics.Count - 1);

                    LootRelicOption opt = relics[_lootIdx];
                    hud?.EndInlineBadges();
                    hud?.ShowFocusAtWorldBounds(opt.relicHolder.GetTooltipOwnerBounds(), opt.transform.position, new Vector2(120f, 120f), XboxIcon.A);
                    GamepadTooltipHelper.Focus(opt.relicHolder.GetTooltipTrigger());

                    if (ConfirmLootChoice(input, lootRelics[0], busy))
                    {
                        GamepadTooltipHelper.ClearOnPageTransition();
                        opt.relicHolder.LootRelicBase();
                        _lootIdx = 0;
                        return;
                    }
                }

                else
                {
                    hud?.EndInlineBadges();
                }

                if (!busy && input.BDown)
                {
                    GamepadTooltipHelper.ClearOnPageTransition();
                    lm.BackFromOptionButtonClicked();
                    _lootIdx = 0;
                }
                else if (!busy && skipActive && input.YDown)
                {
                    GamepadTooltipHelper.ClearOnPageTransition();
                    lm.SkipLoot();
                }
                return;
            }

            // Main Loot package list
            var options = lm.lootOptions
                .Where(o => o != null && o.gameObject.activeInHierarchy && o.transform.localScale.x > 0.2f)
                .OrderByDescending(o => o.transform.position.y)
                .ToList();

            if (options.Count > 0)
            {
                if (input.NavPulse.y != 0)
                {
                    int delta = input.NavPulse.y > 0 ? -1 : 1;
                    _lootIdx = (_lootIdx + delta + options.Count) % options.Count;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
                _lootIdx = Mathf.Clamp(_lootIdx, 0, options.Count - 1);

                LootOption current = options[_lootIdx];
                // Use vanilla Button highlight + BottomRight [A] badge (no yellow focus box!)
                hud?.HideFocusFrame();
                var button = current.GetComponentInChildren<Button>();
                HoverChoiceButton(button);
                hud?.PlaceInlineBadgeOnTransform(current.transform, XboxIcon.A, BadgeAnchor.BottomLeft, 0f);
                hud?.EndInlineBadges();

                if (AcceptReward(input, current, busy))
                {
                    GamepadTooltipHelper.ClearOnPageTransition();
                    HoverChoiceButton(null);
                    bool bound = false;
                    if (button != null)
                    {
                        if (!button.isActiveAndEnabled || !button.IsInteractable()) return;
                        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                            if (button.onClick.GetPersistentMethodName(i) == nameof(LootOption.ChooseLootOption))
                                bound = true;
                    }
                    if (bound) button.onClick.Invoke();
                    else current.ChooseLootOption();
                    _lootIdx = 0;
                    return;
                }
            }
            else
            {
                hud?.HideFocusFrame();
                hud?.EndInlineBadges();
            }

            // Y = Confirm proceed / Skip remaining loot (不拿走人 / 继续出发)
            if (skipActive && !busy && input.YDown)
            {
                GamepadTooltipHelper.ClearOnPageTransition();
                lm.SkipLoot();
            }
        }

        // ==================== STORE ====================
        public void UpdateStore(XboxInputState input)
        {
            var sm = StoreManager.Instance;
            if (sm == null) return;

            var refreshBtn = ReflectionHelpers.GetStoreRefreshButton(sm);
            bool canRefresh = refreshBtn != null && refreshBtn.gameObject.activeInHierarchy;

            // Place inline badges tightly on BottomRight corner of Refresh Store ([X]) and Leave Store ([B]) buttons
            var hud = PromptHUD.Instance;
            hud?.BeginInlineBadges();
            if (canRefresh)
            {
                hud?.PlaceInlineBadgeOnTransform(refreshBtn.transform, XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
            }
            Button leaveBtn = FindStoreLeaveButton();
            if (leaveBtn != null && leaveBtn.gameObject.activeInHierarchy)
            {
                hud?.PlaceInlineBadgeOnTransform(leaveBtn.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
            }
            hud?.EndInlineBadges();

            if (PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy())
            {
                hud?.HideFocusFrame();
                return;
            }

            if (input.BDown)
            {
                GamepadTooltipHelper.ClearOnPageTransition();
                sm.LeaveStore();
                return;
            }

            var entries = BuildStoreEntries(sm);
            if (entries.Count == 0)
            {
                GamepadTooltipHelper.Clear();
                hud?.HideFocusFrame();
                return;
            }

            if (_focusedStoreItem == null || !entries.Any(e => e.Target == _focusedStoreItem.Target))
            {
                _focusedStoreItem = entries[0];
            }
            else
            {
                _focusedStoreItem = entries.First(e => e.Target == _focusedStoreItem.Target);
            }

            if (input.NavPulse != Vector2Int.zero)
            {
                var next = SpatialNavigator.FindNext(entries, _focusedStoreItem, input.NavPulse, e => SpatialNavigator.WorldToScreen(e.WorldPos));
                if (next != null && next.Target != _focusedStoreItem.Target)
                {
                    _focusedStoreItem = next;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (_focusedStoreItem != null)
            {
                hud?.ShowFocusAtWorldPoint(_focusedStoreItem.WorldPos, _focusedStoreItem.FrameSize, XboxIcon.A);
                if (_focusedStoreItem.OnHover != null)
                    _focusedStoreItem.OnHover.Invoke();
                else
                    GamepadTooltipHelper.Clear();

                if (input.ADown)
                {
                    GamepadTooltipHelper.ClearAllUnlocked();
                    _focusedStoreItem.OnSelect?.Invoke();
                    return;
                }
            }

            if (canRefresh && input.XDown)
            {
                refreshBtn.OnButtonClick();
                return;
            }
        }

        private Button FindStoreLeaveButton()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.storeScene == null) return null;
            if (_cachedStoreScene == gm.storeScene && _cachedStoreLeaveBtn != null) return _cachedStoreLeaveBtn;

            _cachedStoreScene = gm.storeScene;
            _cachedStoreLeaveBtn = null;
            var buttons = gm.storeScene.GetComponentsInChildren<Button>(true);
            foreach (var btn in buttons)
            {
                if (btn == null) continue;
                int count = btn.onClick.GetPersistentEventCount();
                for (int i = 0; i < count; i++)
                {
                    string m = btn.onClick.GetPersistentMethodName(i);
                    if (!string.IsNullOrEmpty(m) && m.Contains("LeaveStore"))
                    {
                        _cachedStoreLeaveBtn = btn;
                        return btn;
                    }
                }
            }
            return null;
        }

        private List<StoreEntry> BuildStoreEntries(StoreManager sm)
        {
            var list = new List<StoreEntry>();

            if (sm.cardSlots != null)
            {
                foreach (var slot in sm.cardSlots)
                {
                    if (slot != null && slot.gameObject.activeInHierarchy && slot.haveItem && slot.card != null)
                    {
                        var card = slot.card;
                        list.Add(new StoreEntry
                        {
                            Target = card.gameObject,
                            WorldPos = card.transform.position,
                            FrameSize = new Vector2(185f, 255f),
                            OnHover = () => GamepadTooltipHelper.Focus(card.GetTooltipTrigger()),
                            OnSelect = () => ReflectionHelpers.CardBaseBuyFromStore(card)
                        });
                    }
                }
            }

            if (sm.relicSlots != null)
            {
                foreach (var slot in sm.relicSlots)
                {
                    if (slot != null && slot.gameObject.activeInHierarchy && slot.haveItem && slot.relic != null)
                    {
                        var relic = slot.relic;
                        list.Add(new StoreEntry
                        {
                            Target = relic.gameObject,
                            WorldPos = relic.transform.position,
                            FrameSize = new Vector2(105f, 105f),
                            OnHover = () => GamepadTooltipHelper.Focus(relic.GetTooltipTrigger()),
                            OnSelect = () => ReflectionHelpers.RelicTryBuy(relic)
                        });
                    }
                }
            }

            if (sm.diceUpgradeSlot != null && sm.diceUpgradeSlot.gameObject.activeInHierarchy && sm.diceUpgradeSlot.haveItem)
            {
                var upgrade = sm.diceUpgradeSlot;
                list.Add(new StoreEntry
                {
                    Target = upgrade.gameObject,
                    WorldPos = upgrade.transform.position,
                    FrameSize = new Vector2(125f, 125f),
                    OnSelect = () => ReflectionHelpers.TryBuyDiceUpgrade(upgrade)
                });
            }

            return list;
        }

        // ==================== REST SCENE ====================
        public void UpdateRest(XboxInputState input, RestSceneManager rsm)
        {
            var rawOptions = ReflectionHelpers.GetRestOptions(rsm);
            var options = new List<RestOptionBase>();
            if (rawOptions != null)
            {
                foreach (var o in rawOptions)
                {
                    if (o != null && o.gameObject.activeInHierarchy && o.IsOn())
                        options.Add(o);
                }
            }

            if (options.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            options = options.OrderBy(o => o.transform.position.x).ToList();

            if (input.NavPulse.x != 0)
            {
                _restIdx = (_restIdx + input.NavPulse.x + options.Count) % options.Count;
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            _restIdx = Mathf.Clamp(_restIdx, 0, options.Count - 1);

            RestOptionBase current = options[_restIdx];
            if (_lastHoveredRest != current)
            {
                ClearRestHover();
                var pedEnter = new PointerEventData(EventSystem.current);
                current.OnPointerEnter(pedEnter);
                _lastHoveredRest = current;
            }
            // Use native RestOption hover visual + BottomRight [A] badge (no yellow focus box!)
            var hud = PromptHUD.Instance;
            hud?.HideFocusFrame();
            hud?.BeginInlineBadges();
            hud?.PlaceInlineBadgeOnTransform(current.transform, XboxIcon.A, BadgeAnchor.BottomLeft, 0f);
            hud?.EndInlineBadges();

            if (input.ADown || input.YDown)
            {
                ClearRestHover();
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                current.OnPointerClick(ped);
            }
        }

        // ==================== STORY SCENE ====================
        public void UpdateStory(XboxInputState input)
        {
            var sm = StoryManager.Instance;
            if (sm == null) return;

            var rawChoices = ReflectionHelpers.GetStoryChoices(sm);
            var choices = new List<StoryChoiceButton>();
            if (rawChoices != null)
            {
                foreach (var c in rawChoices)
                {
                    if (c != null && c.gameObject.activeInHierarchy && c.button != null && c.button.interactable)
                        choices.Add(c);
                }
            }

            if (choices.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                GamepadTooltipHelper.Clear();
                return;
            }

            choices = choices.OrderByDescending(c => c.transform.position.y).ToList();

            if (input.NavPulse.y != 0)
            {
                int delta = input.NavPulse.y > 0 ? -1 : 1;
                _storyIdx = (_storyIdx + delta + choices.Count) % choices.Count;
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            _storyIdx = Mathf.Clamp(_storyIdx, 0, choices.Count - 1);

            StoryChoiceButton current = choices[_storyIdx];
            // Use native StoryChoice Button highlight + BottomRight [A] badge (no yellow focus box!)
            var hud = PromptHUD.Instance;
            hud?.HideFocusFrame();
            _storyFrame = Time.frameCount;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);
            HoverChoiceButton(current.button);
            hud?.BeginInlineBadges();
            hud?.PlaceInlineBadgeOnTransform(current.transform, XboxIcon.A, BadgeAnchor.BottomLeft, 0f);
            hud?.EndInlineBadges();
            GamepadTooltipHelper.Focus(current.GetTooltipTrigger());

            if (input.ADown || input.YDown)
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                HoverChoiceButton(null);
                PanelNavigator.Click(current.button);
                _storyIdx = 0;
            }
        }

        // ==================== GENERIC UGUI SELECTABLES (Pause / GameOver / Popups) ====================
        public void UpdateGenericUGUI(XboxInputState input, Transform root, Action onCancel = null, bool allowYConfirmFocused = false)
        {
            if (onCancel != null && input.BDown)
            {
                if (_sliderEditMode)
                {
                    _sliderEditMode = false;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    return;
                }
                onCancel.Invoke();
                return;
            }

            if (_cachedSelectableRoot != root || Time.unscaledTime - _selectableCacheTime > 0.25f)
            {
                _cachedSelectableRoot = root;
                _selectableCacheTime = Time.unscaledTime;
                _cachedSelectables.Clear();
                if (root != null)
                {
                    var found = root.GetComponentsInChildren<Selectable>(includeInactive: false);
                    foreach (var s in found)
                    {
                        if (s != null && s.IsActive() && s.IsInteractable() && s.gameObject.activeInHierarchy)
                        {
                            if (s is Button || s is Toggle || s is Slider || s is TMPro.TMP_Dropdown)
                            {
                                // Skip off-screen controls (e.g., hidden slide-out confirmation buttons)
                                Vector2 p = GetTransformScreenPos(s.transform);
                                if (p.x >= -120f && p.x <= Screen.width + 120f && p.y >= -120f && p.y <= Screen.height + 120f)
                                {
                                    _cachedSelectables.Add(s);
                                }
                            }
                        }
                    }
                }
            }
            _cachedSelectables.RemoveAll(s => s == null || !s.isActiveAndEnabled || !s.IsInteractable());
            var selectables = _cachedSelectables;

            if (selectables.Count == 0)
            {
                _sliderEditMode = false;
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            if (_focusedSelectable == null || !selectables.Contains(_focusedSelectable))
            {
                _focusedSelectable = selectables[0];
                _sliderEditMode = false;
            }
            if (!(_focusedSelectable is Slider))
            {
                _sliderEditMode = false;
            }

            // Sliders: NEVER hijack Left/Right passively!
            // - LT / RT adjusts volume directly at any time
            // - Pressing A enters explicit slider edit mode (Left/Right adjusts, A/B exits)
            // - Otherwise Left/Right ALWAYS navigates cleanly across cards/buttons!
            if (_focusedSelectable is Slider focusedSlider)
            {
                int triggerDir = 0;
                if (input.LTDown) { triggerDir = -1; _sliderRepeatTimer = 0.28f; }
                else if (input.RTDown) { triggerDir = 1; _sliderRepeatTimer = 0.28f; }
                else if (input.LTHeld || input.RTHeld)
                {
                    _sliderRepeatTimer -= Time.unscaledDeltaTime;
                    if (_sliderRepeatTimer <= 0f)
                    {
                        triggerDir = input.RTHeld ? 1 : -1;
                        _sliderRepeatTimer = 0.11f;
                    }
                }

                if (triggerDir != 0)
                {
                    float step = focusedSlider.wholeNumbers ? 1f : (focusedSlider.maxValue - focusedSlider.minValue) * 0.1f;
                    focusedSlider.value = Mathf.Clamp(focusedSlider.value + triggerDir * step, focusedSlider.minValue, focusedSlider.maxValue);
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (_sliderEditMode && _focusedSelectable is Slider editSlider)
            {
                if (input.NavPulse.x != 0)
                {
                    float step = editSlider.wholeNumbers ? 1f : (editSlider.maxValue - editSlider.minValue) * 0.1f;
                    editSlider.value = Mathf.Clamp(editSlider.value + input.NavPulse.x * step, editSlider.minValue, editSlider.maxValue);
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
                else if (input.NavPulse.y != 0)
                {
                    // Pressing Up/Down also cleanly exits slider edit mode and moves to next row
                    _sliderEditMode = false;
                    Selectable next = SpatialNavigator.FindNext(selectables, _focusedSelectable, input.NavPulse, s => GetTransformScreenPos(s.transform));
                    if (next != null && next != _focusedSelectable)
                    {
                        _focusedSelectable = next;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                    }
                }
            }
            else if (input.NavPulse != Vector2Int.zero)
            {
                Selectable next = SpatialNavigator.FindNext(selectables, _focusedSelectable, input.NavPulse, s => GetTransformScreenPos(s.transform));
                if (next != null && next != _focusedSelectable)
                {
                    _focusedSelectable = next;
                    _sliderEditMode = false;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (_focusedSelectable != null)
            {
                ShowFocusOnTransform(_focusedSelectable.transform, new Vector2(180f, 56f), XboxIcon.A);
                if (input.ADown || (allowYConfirmFocused && input.YDown))
                {
                    if (_focusedSelectable is Slider)
                    {
                        _sliderEditMode = !_sliderEditMode;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    }
                    else if (_focusedSelectable is Button btn)
                    {
                        btn.onClick.Invoke();
                        _selectableCacheTime = -1f; // Refresh immediately in case a confirmation sub-card opened!
                        AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    }
                    else if (_focusedSelectable is Toggle toggle)
                    {
                        toggle.isOn = !toggle.isOn;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    }
                    else if (_focusedSelectable is TMPro.TMP_Dropdown dropdown)
                    {
                        if (dropdown.options != null && dropdown.options.Count > 0)
                        {
                            dropdown.value = (dropdown.value + 1) % dropdown.options.Count;
                            dropdown.RefreshShownValue();
                            AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                        }
                    }
                }
            }

        }

        public static Vector2 GetTransformScreenPos(Transform t)
        {
            if (t == null) return Vector2.zero;
            Canvas canvas = t.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return new Vector2(t.position.x, t.position.y);
            }
            Camera cam = (canvas != null && canvas.worldCamera != null) ? canvas.worldCamera : Camera.main;
            return SpatialNavigator.WorldToScreen(t.position, cam);
        }

        public static void ShowFocusOnTransform(Transform t, Vector2 fallbackSize, XboxIcon? badge)
        {
            if (t == null)
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            Vector2 sp = GetTransformScreenPos(t);
            Vector2 size = fallbackSize;

            if (t is RectTransform rt)
            {
                Vector3[] corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Canvas canvas = t.GetComponentInParent<Canvas>();
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    ? (canvas.worldCamera != null ? canvas.worldCamera : Camera.main)
                    : null;

                Vector2 c0 = cam != null ? (Vector2)cam.WorldToScreenPoint(corners[0]) : (Vector2)corners[0];
                Vector2 c2 = cam != null ? (Vector2)cam.WorldToScreenPoint(corners[2]) : (Vector2)corners[2];
                Vector2 computed = new Vector2(Mathf.Abs(c2.x - c0.x) + 16f, Mathf.Abs(c2.y - c0.y) + 14f);
                if (computed.x > 24f && computed.y > 20f && computed.x < Screen.width * 0.85f && computed.y < Screen.height * 0.85f)
                {
                    sp = (c0 + c2) * 0.5f;
                    size = computed;
                }
            }

            PromptHUD.Instance?.ShowFocusAtScreenRect(sp, size, badge);
        }
    }
}
