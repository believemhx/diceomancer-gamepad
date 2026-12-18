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
        private int _storyIdx;
        private int _restIdx;
        private StoreEntry _focusedStoreItem;
        private Selectable _focusedSelectable;
        private Transform _cachedSelectableRoot;
        private float _selectableCacheTime;
        private readonly List<Selectable> _cachedSelectables = new List<Selectable>();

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
            _focusedStoreItem = null;
            _focusedSelectable = null;
        }

        // ==================== MAIN MENU ====================
        public void UpdateMainMenu(XboxInputState input, MainMenu mainMenu)
        {
            // Check if a popup panel (NewGamePanel or AbandonRunPanel) is active on top of MainMenu
            var newGamePanel = ReflectionHelpers.GetNewGamePanel(mainMenu);
            if (newGamePanel != null && newGamePanel.gameObject.activeInHierarchy)
            {
                UpdateGenericUGUI(input, newGamePanel.transform, "选择选项", () => newGamePanel.gameObject.SetActive(false));
                return;
            }

            var abandonPanel = ReflectionHelpers.GetAbandonPanel(mainMenu);
            if (abandonPanel != null && abandonPanel.gameObject.activeInHierarchy)
            {
                UpdateGenericUGUI(input, abandonPanel.transform, "确认操作", () => abandonPanel.gameObject.SetActive(false));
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
            ShowFocusOnTransform(current.transform, new Vector2(280f, 70f), XboxIcon.A);

            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadUD, "切换选项"),
                new PromptEntry(XboxIcon.A, "确认"),
                new PromptEntry(XboxIcon.RS, "虚拟指针")
            );

            if (input.ADown)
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
                pm.Resume();
                return;
            }

            if (input.BDown)
            {
                // If ExitGame or AbandonRun confirmation card is open, cancel it first instead of closing PauseMenu
                if (TryCancelPauseSubCard(pm))
                {
                    _selectableCacheTime = -1f;
                    return;
                }
                pm.Resume();
                return;
            }

            UpdateGenericUGUI(input, pm.transform, "设置菜单", () =>
            {
                if (!TryCancelPauseSubCard(pm)) pm.Resume();
            });
        }

        private static bool TryCancelPauseSubCard(PauseMenu pm)
        {
            var exitCard = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "exitGameCard")?.GetValue(pm) as SettingCardWhichCanCenter;
            var abandonCard = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "abandonRunCard")?.GetValue(pm) as SettingCardWhichCanCenter;
            var panelField = HarmonyLib.AccessTools.Field(typeof(SettingCardWhichCanCenter), "panel");

            if (exitCard != null && panelField?.GetValue(exitCard) is Image exitPanel && exitPanel != null && exitPanel.gameObject.activeSelf)
            {
                pm.CancelQuit();
                return true;
            }
            if (abandonCard != null && panelField?.GetValue(abandonCard) is Image abandonPanel && abandonPanel != null && abandonPanel.gameObject.activeSelf)
            {
                pm.CancelAbandonRun();
                return true;
            }
            return false;
        }

        // ==================== SHOW CARDS (DECK VIEWER) ====================
        public void UpdateShowCards(XboxInputState input, float dt)
        {
            var um = UIManager.Instance;
            var cm = CardManager.Instance;
            if (um == null || cm == null) return;

            if (input.BDown || input.RBTap)
            {
                um.StopShowingDecks();
                return;
            }

            if (um.HasScrollBar())
            {
                float scroll = 0f;
                if (Mathf.Abs(input.LeftStick.y) > 0.25f) scroll = -input.LeftStick.y * dt * 2.8f;
                else if (Mathf.Abs(input.RightStick.y) > 0.25f) scroll = -input.RightStick.y * dt * 2.8f;
                else if (input.NavPulse.y != 0) scroll = -input.NavPulse.y * 0.45f;

                if (Mathf.Abs(scroll) > 0.001f)
                {
                    ReflectionHelpers.CardManagerScrollCards(cm, scroll);
                }
            }

            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.LS, "滚动浏览"),
                new PromptEntry(XboxIcon.RS, "悬停看卡"),
                new PromptEntry(XboxIcon.B, "关闭")
            );
        }

        // ==================== LOOT ====================
        public void UpdateLoot(XboxInputState input)
        {
            var lm = LootManager.Instance;
            if (lm == null) return;

            if (PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy())
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            // Y still triggers The One Dice to alter loot quantity!
            if (input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

            var lootCards = ReflectionHelpers.GetLootCards(lm);
            var lootRelics = ReflectionHelpers.GetLootRelics(lm);

            // Sub-screen 1: Picking from Loot Cards
            if (lootCards != null && lootCards.Count > 0)
            {
                var cards = lootCards.Where(c => c != null && c.gameObject.activeInHierarchy).OrderBy(c => c.transform.position.x).ToList();
                if (cards.Count > 0)
                {
                    if (input.NavPulse.x != 0)
                    {
                        _lootIdx = (_lootIdx + input.NavPulse.x + cards.Count) % cards.Count;
                        AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                    }
                    _lootIdx = Mathf.Clamp(_lootIdx, 0, cards.Count - 1);

                    CardBase card = cards[_lootIdx];
                    PromptHUD.Instance?.ShowFocusAtWorldPoint(card.transform.position, new Vector2(205f, 285f), XboxIcon.A);
                    GamepadTooltipHelper.Focus(card.GetTooltipTrigger());

                    PromptHUD.Instance?.SetPrompts(
                        new PromptEntry(XboxIcon.DPadLR, "选卡牌"),
                        new PromptEntry(XboxIcon.A, "加入牌库"),
                        new PromptEntry(XboxIcon.Y, "唯一骰子"),
                        new PromptEntry(XboxIcon.B, "返回列表")
                    );

                    if (input.ADown)
                    {
                        GamepadTooltipHelper.ClearAllUnlocked();
                        AudioManager.Instance?.PlaySFXOnce("CardUISelected");
                        ReflectionHelpers.CardBaseTakeLoot(card);
                        _lootIdx = 0;
                        return;
                    }
                }

                if (input.BDown)
                {
                    GamepadTooltipHelper.ClearAllUnlocked();
                    lm.BackFromOptionButtonClicked();
                    _lootIdx = 0;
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
                    PromptHUD.Instance?.ShowFocusAtWorldPoint(opt.transform.position, new Vector2(240f, 240f), XboxIcon.A);
                    GamepadTooltipHelper.Focus(opt.relicHolder.GetTooltipTrigger());

                    PromptHUD.Instance?.SetPrompts(
                        new PromptEntry(XboxIcon.DPadLR, "选遗物"),
                        new PromptEntry(XboxIcon.A, "拾取遗物"),
                        new PromptEntry(XboxIcon.Y, "唯一骰子"),
                        new PromptEntry(XboxIcon.B, "返回列表")
                    );

                    if (input.ADown)
                    {
                        GamepadTooltipHelper.ClearAllUnlocked();
                        AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                        opt.relicHolder.LootRelicBase();
                        _lootIdx = 0;
                        return;
                    }
                }

                if (input.BDown)
                {
                    GamepadTooltipHelper.ClearAllUnlocked();
                    lm.BackFromOptionButtonClicked();
                    _lootIdx = 0;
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
                ShowFocusOnTransform(current.transform, new Vector2(360f, 92f), XboxIcon.A);

                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.DPadUD, "切换战利品"),
                    new PromptEntry(XboxIcon.A, "领取/展开"),
                    new PromptEntry(XboxIcon.Y, "骰子改数量"),
                    new PromptEntry(XboxIcon.X, "全部跳过")
                );

                if (input.ADown)
                {
                    current.OptionClicked();
                    current.ChooseLootOption();
                    _lootIdx = 0;
                    return;
                }
            }
            else
            {
                PromptHUD.Instance?.HideFocusFrame();
            }

            if (input.XDown)
            {
                lm.SkipLoot();
            }
        }

        // ==================== STORE ====================
        public void UpdateStore(XboxInputState input)
        {
            var sm = StoreManager.Instance;
            if (sm == null) return;

            if (PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy())
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            if (input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

            if (input.BDown)
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                sm.LeaveStore();
                return;
            }

            var entries = BuildStoreEntries(sm);
            if (entries.Count == 0)
            {
                GamepadTooltipHelper.Clear();
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.B, "离开商店"),
                    new PromptEntry(XboxIcon.Y, "唯一骰子")
                );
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
                PromptHUD.Instance?.ShowFocusAtWorldPoint(_focusedStoreItem.WorldPos, _focusedStoreItem.FrameSize, XboxIcon.A);
                if (_focusedStoreItem.OnHover != null)
                    _focusedStoreItem.OnHover.Invoke();
                else
                    GamepadTooltipHelper.Clear();

                if (input.ADown)
                {
                    GamepadTooltipHelper.ClearAllUnlocked();
                    _focusedStoreItem.OnSelect?.Invoke();
                }
            }

            var refreshBtn = ReflectionHelpers.GetStoreRefreshButton(sm);
            bool canRefresh = refreshBtn != null && refreshBtn.gameObject.activeInHierarchy;
            if (canRefresh && input.XDown)
            {
                refreshBtn.OnButtonClick();
                return;
            }

            var prompts = new List<PromptEntry>
            {
                new PromptEntry(XboxIcon.DPad, "挑选商品"),
                new PromptEntry(XboxIcon.A, "购买"),
                new PromptEntry(XboxIcon.Y, "骰子改价格")
            };
            if (canRefresh) prompts.Add(new PromptEntry(XboxIcon.X, "刷新商店"));
            prompts.Add(new PromptEntry(XboxIcon.B, "离开商店"));
            PromptHUD.Instance?.SetPrompts(prompts.ToArray());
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
            if (input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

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
            ShowFocusOnTransform(current.transform, new Vector2(260f, 320f), XboxIcon.A);

            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadLR, "选择休整"),
                new PromptEntry(XboxIcon.A, "确认"),
                new PromptEntry(XboxIcon.Y, "骰子改数值")
            );

            if (input.ADown)
            {
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                current.OnPointerClick(ped);
            }
        }

        // ==================== STORY SCENE ====================
        public void UpdateStory(XboxInputState input)
        {
            var sm = StoryManager.Instance;
            if (sm == null) return;

            if (input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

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
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.Y, "唯一骰子"),
                    new PromptEntry(XboxIcon.RS, "虚拟指针")
                );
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
            ShowFocusOnTransform(current.transform, new Vector2(560f, 78f), XboxIcon.A);
            GamepadTooltipHelper.Focus(current.GetTooltipTrigger());

            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadUD, "切换选项"),
                new PromptEntry(XboxIcon.A, "选择"),
                new PromptEntry(XboxIcon.Y, "骰子改数值")
            );

            if (input.ADown)
            {
                GamepadTooltipHelper.ClearAllUnlocked();
                current.button.onClick.Invoke();
                _storyIdx = 0;
            }
        }

        // ==================== GENERIC UGUI SELECTABLES (Pause / GameOver / Popups) ====================
        public void UpdateGenericUGUI(XboxInputState input, Transform root, string contextLabel, Action onCancel = null)
        {
            if (onCancel != null && input.BDown)
            {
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
                                _cachedSelectables.Add(s);
                            }
                        }
                    }
                }
            }
            var selectables = _cachedSelectables;

            if (selectables.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.RS, "虚拟指针"),
                    new PromptEntry(XboxIcon.B, "返回")
                );
                return;
            }

            if (_focusedSelectable == null || !selectables.Contains(_focusedSelectable))
            {
                _focusedSelectable = selectables[0];
            }

            // Special handling for Sliders: Left/Right adjusts value directly!
            if (_focusedSelectable is Slider slider && input.NavPulse.x != 0)
            {
                float step = slider.wholeNumbers ? 1f : (slider.maxValue - slider.minValue) * 0.08f;
                slider.value = Mathf.Clamp(slider.value + input.NavPulse.x * step, slider.minValue, slider.maxValue);
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            else if (input.NavPulse != Vector2Int.zero)
            {
                Selectable next = SpatialNavigator.FindNext(selectables, _focusedSelectable, input.NavPulse, s => GetTransformScreenPos(s.transform));
                if (next != null && next != _focusedSelectable)
                {
                    _focusedSelectable = next;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (_focusedSelectable != null)
            {
                ShowFocusOnTransform(_focusedSelectable.transform, new Vector2(180f, 56f), XboxIcon.A);
                if (input.ADown)
                {
                    if (_focusedSelectable is Button btn)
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

            var prompts = new List<PromptEntry>
            {
                new PromptEntry(XboxIcon.DPad, contextLabel),
                new PromptEntry(XboxIcon.A, "确认/切换")
            };
            if (onCancel != null) prompts.Add(new PromptEntry(XboxIcon.B, "返回"));
            prompts.Add(new PromptEntry(XboxIcon.RS, "虚拟指针"));
            PromptHUD.Instance?.SetPrompts(prompts.ToArray());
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
