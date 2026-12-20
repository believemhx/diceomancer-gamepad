using System.Collections.Generic;
using System.Reflection;
using Card;
using Career;
using Collection;
using Combat;
using Command;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using HarmonyLib;
using Relic;
using RollNumber;
using SmallGames;
using SmallGames.Fishing;
using SmallGames.WorldBetween;
using UI;
using UI.Buttons;
using UI.Buttons.SpecialButton;
using UI.Tooltip;
using UI.ManaCustomColor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Utilities;
using Utilities.Audio;
using static DiceomancerGamepad.Navigation.NonBattleNavigator;

namespace DiceomancerGamepad.Navigation
{
    // Shared spatial focus for panels containing both Unity UI and world sprites.
    internal sealed class PanelNavigator
    {
        private readonly List<Component> _items = new();
        private Component _focus;
        private int _lastFrame;
        private GameObject _bookRoot;
        private bool _usedBook;
        private float _refreshAt;
        private Button _prevPage, _nextPage;
        private static readonly FieldInfo DieCollider = AccessTools.Field(typeof(RollNumberSettingMenuButton), "iconCollider");
        private static readonly FieldInfo BuyCollider = AccessTools.Field(typeof(ButtonForUpgrade), "col2D");
        private static readonly FieldInfo LeftRightCollider = AccessTools.Field(typeof(AscensionLevelButton), "col2D");
        private static readonly FieldInfo CurrentGame = AccessTools.Field(typeof(SmallGameManager), "_currentSmallGame");
        private static readonly FieldInfo CurrentTip = AccessTools.Field(typeof(TutorialManager), "_currentTip");
        private static readonly FieldInfo TipPrev = AccessTools.Field(typeof(TutorialBase), "previous");
        private static readonly FieldInfo SkipTip = AccessTools.Field(typeof(TutorialManager), "skipButton");
        private static readonly FieldInfo TipNext = AccessTools.Field(typeof(TutorialBase), "next");
        private static readonly FieldInfo BookContent = AccessTools.Field(typeof(CollectionManager), "content");
        private static readonly FieldInfo CardEntries = AccessTools.Field(typeof(SubCollectionCards), "_knownCardBases");
        private static readonly FieldInfo RelicEntries = AccessTools.Field(typeof(SubCollectionRelics), "_relicsInThisPage");
        private static readonly FieldInfo EndCards = AccessTools.Field(typeof(CardsOnBook), "_generatedCardBases");
        private static readonly FieldInfo EndRelics = AccessTools.Field(typeof(RelicsOnBook), "_generatedRelics");
        private static readonly FieldInfo Settings = AccessTools.Field(typeof(RollNumberManager), "rollNumberSettingMenuButton");
        private static readonly FieldInfo DiceMenu = AccessTools.Field(typeof(RollNumberSettingMenuButton), "_currentMenu");
        private static readonly FieldInfo UpgradeOptions = AccessTools.Field(typeof(CareerUpgradeManager), "_careerUpgradeOptions");
        private static readonly FieldInfo UpgradeDetail = AccessTools.Field(typeof(CareerUpgradeManager), "careerUpgradeDetail");
        private static readonly MethodInfo ScrollTree = AccessTools.Method(typeof(CareerUpgradeManager), "Scroll");
        private static readonly FieldInfo HomeTag = AccessTools.Field(typeof(SmallGameMainMenuButton), "buttonTag");
        private static readonly FieldInfo Ascension = AccessTools.Field(typeof(SmallGameMainMenu), "ascensionBox");
        private static readonly FieldInfo BoxOpen = AccessTools.Field(typeof(AscensionBox), "_isAscensionOpen");
        private static readonly FieldInfo BoxLeft = AccessTools.Field(typeof(AscensionBox), "leftButton");
        private static readonly FieldInfo BoxRight = AccessTools.Field(typeof(AscensionBox), "rightButton");

        internal static SmallGameBase ActiveGame => SmallGameManager.Instance != null
            ? CurrentGame?.GetValue(SmallGameManager.Instance) as SmallGameBase : null;

        private static bool Usable(Behaviour b) => b != null && b.isActiveAndEnabled
            && (!(b is Selectable s) || s.IsInteractable());

        internal static bool Click(Button button)
        {
            if (!Usable(button)) return false;
            button.onClick.Invoke();
            return true;
        }

        private static Collider2D SpriteCollider(MonoBehaviour sprite) => sprite switch
        {
            RollNumberSettingMenuButton => DieCollider?.GetValue(sprite) as Collider2D,
            ButtonForUpgrade => BuyCollider?.GetValue(sprite) as Collider2D,
            AscensionLevelButton => LeftRightCollider?.GetValue(sprite) as Collider2D,
            _ => sprite.GetComponent<Collider2D>()
        };

        private static bool ClickSprite(MonoBehaviour sprite)
        {
            if (!Usable(sprite)) return false;
            var collider = SpriteCollider(sprite);
            if (!Usable(collider)) return false;
            sprite.SendMessage("OnMouseUpAsButton", SendMessageOptions.DontRequireReceiver);
            return true;
        }

        private static void Hover(Component item, bool enter)
        {
            if (item == null || !item.gameObject.activeInHierarchy) return;
            if (item is SmallGameMainMenuButton)
                item.SendMessage(enter ? "OnMouseEnter" : "OnMouseExit", SendMessageOptions.DontRequireReceiver);
            else if (item is BaseBookmark || item is CollectionTextEntry)
            {
                var data = new PointerEventData(EventSystem.current);
                if (enter && item is IPointerEnterHandler e) e.OnPointerEnter(data);
                if (!enter && item is IPointerExitHandler x) x.OnPointerExit(data);
            }
        }

        private void Clear()
        {
            _bookRoot = null;
            Hover(_focus, false);
            _focus = null;
            _items.Clear();
            GamepadTooltipHelper.Clear();
            PromptHUD.Instance?.HideFocusFrame();
        }

        public void EndFrame()
        {
            if (!_usedBook) _bookRoot = null;
            _usedBook = false;
            if (_lastFrame != Time.frameCount && _focus != null)
            {
                Hover(_focus, false);
                _focus = null;
                _items.Clear();
            }
        }

        private static Vector2 Position(Component c) => GetTransformScreenPos(c.transform);

        private Component Navigate(XboxInputState input, XboxIcon? badge = XboxIcon.A)
        {
            _lastFrame = Time.frameCount;
            if (_items.Count == 0) { Clear(); return null; }
            var next = _focus != null && _items.Contains(_focus) ? _focus :
                SpatialNavigator.FindClosestToCenter(_items, Position);
            if (input.NavPulse != Vector2Int.zero)
                next = SpatialNavigator.FindNext(_items, next, input.NavPulse, Position) ?? next;
            if (next != _focus)
            {
                Hover(_focus, false);
                _focus = next;
                Hover(next, true);
                if (input.NavPulse != Vector2Int.zero) AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }
            var hud = PromptHUD.Instance;
            if (next is SmallGameMainMenuButton menuButton)
            {
                // The native hover animation already highlights the selected tag.
                hud?.HideFocusFrame();
                var tag = HomeTag?.GetValue(menuButton) as SpriteRenderer;
                hud?.PlaceMenuBadge(tag != null ? tag.transform : menuButton.transform);
            }
            else if (next is CardBase card)
            {
                hud?.ShowFocusAtWorldBounds(card.GetTooltipOwnerBounds(), card.transform.position, new Vector2(180, 245), null);
                GamepadTooltipHelper.Focus(card.GetTooltipTrigger());
            }
            else if (next is RelicHolder relic)
            {
                hud?.ShowFocusAtWorldBounds(relic.GetTooltipOwnerBounds(), relic.transform.position, new Vector2(76, 76), null);
                GamepadTooltipHelper.Focus(relic.GetTooltipTrigger());
            }
            else
            {
                var col = next.GetComponent<Collider2D>();
                if (col != null && col.enabled)
                    hud?.ShowFocusAtWorldBounds(col.bounds, next.transform.position, new Vector2(78, 78), badge);
                else ShowFocusOnTransform(next.transform, new Vector2(110, 48), next is AchievementInBook ? null : badge);
                GamepadTooltipHelper.Focus(next.GetComponent<TooltipTrigger>());
            }
            return next;
        }

        private void AddControls<T>(Component root, bool offscreen = false) where T : Behaviour
        {
            if (root == null) return;
            foreach (var item in root.GetComponentsInChildren<T>(false))
            {
                if (!Usable(item)) continue;
                if (item is SmallGameMainMenuButton && item.GetComponent<Collider2D>()?.enabled != true) continue;
                if (!offscreen)
                {
                    Vector2 pos = Position(item);
                    if (pos.x < 0 || pos.x > Screen.width || pos.y < 0 || pos.y > Screen.height) continue;
                }
                _items.Add(item);
            }
        }

        private void AddEntries<T>(Component owner, FieldInfo field) where T : Component
        {
            if (owner == null || !(field?.GetValue(owner) is List<T> list)) return;
            foreach (var entry in list)
                if (entry != null && entry.gameObject.activeInHierarchy && !_items.Contains(entry)) _items.Add(entry);
        }

        private void Activate(Component item)
        {
            if (item == null) return;
            if (item is Button button) Click(button);
            else if (item is Toggle toggle) toggle.isOn = !toggle.isOn;
            else if (item is IPointerClickHandler clickable)
                clickable.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            else return;
            Clear();
        }

        private static void Badge(Button button, XboxIcon icon)
        {
            if (Usable(button)) PromptHUD.Instance?.PlaceInlineBadgeOnTransform(button.transform, icon, BadgeAnchor.BottomLeft, 0f);
        }

        public bool Modal(XboxInputState input)
        {
            var log = LogManager.Instance;
            if (log != null && log.GetIsShowing())
            {
                Clear();
                PromptHUD.Instance?.ResetInlineBadges();
                PromptHUD.Instance?.HideCardTopPrompts();
                PromptHUD.Instance?.ShowModeHintBanner(new PromptEntry(XboxIcon.DPadUD, "滚动日志"), new PromptEntry(XboxIcon.B, "关闭"));
                if (input.BDown)
                {
                    log.ToggleLog();
                    PromptHUD.Instance?.HideModeHintBanner();
                }
                else if (log.scrollRect != null)
                {
                    float dir = input.DPad.y + input.LeftStick.y + (input.LTHeld ? 1 : 0) - (input.RTHeld ? 1 : 0);
                    if (dir != 0) log.scrollRect.verticalNormalizedPosition = Mathf.Clamp01(
                        log.scrollRect.verticalNormalizedPosition + dir * Time.unscaledDeltaTime * 0.5f);
                }
                return true;
            }
            var credits = SceneObjectTracker.Credits;
            var colors = SceneObjectTracker.ManaColors;
            var result = SceneObjectTracker.TutorialResult;
            if (!Usable(credits) && !Usable(colors) && !Usable(result)) return false;
            var hud = PromptHUD.Instance;
            hud?.ResetInlineBadges();
            hud?.HideCardTopPrompts();
            hud?.HideModeHintBanner();
            if (Usable(credits))
            {
                hud?.ShowModeHintBanner(new PromptEntry(XboxIcon.DPadUD, "滚动"), new PromptEntry(XboxIcon.B, "返回"));
                hud?.HideFocusFrame();
                if (input.BDown) credits.CloseCredit();
                else
                {
                    var bar = credits.GetComponentInChildren<Scrollbar>();
                    if (bar != null) bar.value += (input.DPad.y + input.LeftStick.y) * Time.unscaledDeltaTime * 0.45f;
                }
                return true;
            }
            _items.Clear();
            if (Usable(result))
            {
                AddControls<Button>(result);
                var restart = Navigate(input);
                if (input.ADown || input.YDown) Activate(restart);
                return true;
            }
            AddControls<ManaColorBase>(colors);
            AddControls<Button>(colors);
            AddControls<Slider>(colors);
            var current = Navigate(input);
            hud?.ShowModeHintBanner(new PromptEntry(XboxIcon.LT, "减少"), new PromptEntry(XboxIcon.RT, "增加"),
                new PromptEntry(XboxIcon.B, "保存返回"));
            if (current is Slider slider)
            {
                float direction = (input.RTHeld ? 1f : 0f) - (input.LTHeld ? 1f : 0f);
                if (direction != 0) slider.value += direction * (slider.maxValue - slider.minValue) * Time.unscaledDeltaTime * 0.5f;
            }
            if (input.ADown || input.YDown) Activate(current);
            else if (input.BDown)
            {
                Clear();
                colors.SaveAndBackButton();
            }
            return true;
        }

        public void Tutorial(XboxInputState input)
        {
            var tm = TutorialManager.Instance;
            var tip = tm != null ? CurrentTip?.GetValue(tm) as TutorialBase : null;
            var skipRoot = tm != null ? SkipTip?.GetValue(tm) as GameObject : null;
            var skip = skipRoot != null ? skipRoot.GetComponentInChildren<Button>() : null;
            var next = tip != null ? TipNext?.GetValue(tip) as Button : null;
            var prev = tip != null ? TipPrev?.GetValue(tip) as Button : null;
            var hud = PromptHUD.Instance;
            hud?.HideFocusFrame();
            hud?.BeginInlineBadges();
            Badge(next, XboxIcon.A);
            Badge(prev, XboxIcon.LT);
            Badge(skip, XboxIcon.B);
            hud?.EndInlineBadges();
            if (input.BDown)
            {
                // Tutorial commands wait on a completion source. Use the panel's own handlers.
                if (!Click(skip)) Click(prev);
            }
            else if (input.ADown || input.YDown || input.RTDown || input.NavPulse.x > 0) Click(next);
            else if (input.LTDown || input.NavPulse.x < 0) Click(prev);
        }

        private void BindPages(Component page, bool result)
        {
            if (page == null || !page.gameObject.activeInHierarchy) return;
            _prevPage = AccessTools.Field(page.GetType(), result ? "previousButton" : "previousPageButton")?.GetValue(page) as Button;
            _nextPage = AccessTools.Field(page.GetType(), result ? "nextButton" : "nextPageButton")?.GetValue(page) as Button;
        }

        private void CollectBook(GameObject root, bool result)
        {
            _bookRoot = root;
            _refreshAt = Time.unscaledTime + 0.2f;
            _prevPage = _nextPage = null;
            _items.Clear();
            var panel = root.transform;
            AddControls<BaseBookmark>(panel);
            AddControls<CollectionTextEntry>(panel, offscreen: true);
            AddControls<AchievementInBook>(panel);
            AddControls<Button>(panel);
            AddControls<Toggle>(panel);
            if (!result)
            {
                var cards = panel.GetComponentInChildren<SubCollectionCards>();
                var relics = panel.GetComponentInChildren<SubCollectionRelics>();
                BindPages(cards, false);
                BindPages(relics, false);
                BindPages(panel.GetComponentInChildren<SubCollectionCareers>(), false);
                AddEntries<CardBase>(cards, CardEntries);
                AddEntries<RelicHolder>(relics, RelicEntries);
            }
            else
            {
                var cards = panel.GetComponentInChildren<CardsOnBook>();
                var relics = panel.GetComponentInChildren<RelicsOnBook>();
                BindPages(cards, true);
                BindPages(relics, true);
                AddEntries<CardBase>(cards, EndCards);
                AddEntries<RelicHolder>(relics, EndRelics);
            }
        }

        public void Book(XboxInputState input, GameOverScreen result = null)
        {
            _usedBook = true;
            if (result != null && input.XDown)
            {
                Clear();
                result.ToggleLog();
                return;
            }
            var book = CollectionManager.Instance;
            GameObject root = result != null ? result.gameObject :
                book != null ? BookContent?.GetValue(book) as GameObject : null;
            if (result == null && (input.BDown || input.RBTap))
            {
                Clear();
                UIManager.Instance.PlayerBookButton();
                return;
            }
            if (root == null || !root.activeInHierarchy) return;
            if (root != _bookRoot || Time.unscaledTime >= _refreshAt || input.NavPulse != Vector2Int.zero ||
                input.ADown || input.YDown || input.LTDown || input.RTDown ||
                _items.Exists(item => item == null || !item.gameObject.activeInHierarchy))
                CollectBook(root, result != null);
            var hud = PromptHUD.Instance;
            hud?.BeginInlineBadges();
            Badge(_prevPage, XboxIcon.LT);
            Badge(_nextPage, XboxIcon.RT);
            if (result == null)
            {
                var back = ReflectionHelpers.GetUIManagerBackButton(UIManager.Instance);
                if (back != null && back.activeInHierarchy)
                    hud?.PlaceInlineBadgeOnTransform(back.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
            }
            hud?.EndInlineBadges();
            if ((input.LTDown && Click(_prevPage)) || (input.RTDown && Click(_nextPage)))
            {
                Clear();
                return;
            }
            var selected = Navigate(input);
            if (selected is CollectionTextEntry entry)
            {
                var scroll = entry.GetComponentInParent<ScrollRect>();
                if (scroll != null && scroll.vertical && scroll.content != null && scroll.viewport != null)
                {
                    var viewport = scroll.viewport;
                    float range = scroll.content.rect.height - viewport.rect.height;
                    if (range > 0f)
                    {
                        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, entry.transform);
                        float delta = Mathf.Max(0f, bounds.max.y - viewport.rect.yMax) +
                                      Mathf.Min(0f, bounds.min.y - viewport.rect.yMin);
                        if (Mathf.Abs(delta) > 0.5f)
                            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + delta / range);
                    }
                }
            }
            if (input.ADown || input.YDown) Activate(selected);
        }

        public bool DiceSettings(XboxInputState input)
        {
            var manager = RollNumberManager.Instance;
            var button = Settings?.GetValue(manager) as RollNumberSettingMenuButton;
            if (!Usable(button) || !Usable(SpriteCollider(button))) return false;
            var hud = PromptHUD.Instance;
            if (!button.isShowingMenu)
            {
                if (!ReflectionHelpers.IsRnmReady(manager)) return false;
                hud?.BeginInlineBadges();
                hud?.PlaceInlineBadgeOnTransform(button.transform, XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
                hud?.EndInlineBadges();
                if (!input.XDown || !ClickSprite(button)) return false;
                hud?.HideCardTopPrompts();
                hud?.HideFocusFrame();
                return true;
            }

            if (input.BDown || input.XDown)
            {
                Clear();
                ClickSprite(button);
                return true;
            }
            var menu = DiceMenu?.GetValue(button) as RollNumberSettingMenu;
            _items.Clear();
            AddControls<DiceModeSettingButton>(menu);
            AddControls<Button>(menu);
            var selected = Navigate(input);
            if (input.ADown || input.YDown) Activate(selected);
            return true;
        }

        private void UpgradeTree(XboxInputState input, CareerUpgradeManager manager)
        {
            if (input.BDown)
            {
                Clear();
                manager.CloseUpgradePanel();
                return;
            }
            _items.Clear();
            AddEntries<CareerUpgradeOption>(manager, UpgradeOptions);
            var option = Navigate(input) as CareerUpgradeOption;
            if (option == null) return;
            var hud = PromptHUD.Instance;
            float y = Position(option).y / Screen.height;
            if (y < 0.16f || y > 0.84f)
            {
                float dy = Mathf.Clamp(y - 0.5f, -1f, 1f) * Time.unscaledDeltaTime * 6f;
                ScrollTree?.Invoke(manager, new object[] { dy });
            }
            if (manager.currentHighlightedOption != null && manager.currentHighlightedOption != option)
                manager.UnHighLightAllOption();
            if (input.ADown && manager.currentHighlightedOption != option)
                manager.HighLightOption(option);

            var detail = UpgradeDetail?.GetValue(manager) as CareerUpgradeDetail;
            var unlock = detail != null ? detail.unlockButton : null;
            bool canPress = manager.currentHighlightedOption == option && Usable(unlock)
                && Usable(SpriteCollider(unlock));
            hud?.BeginInlineBadges();
            if (canPress) hud?.PlaceInlineBadgeOnTransform(unlock.transform, XboxIcon.Y, BadgeAnchor.BottomLeft, 0f);
            hud?.EndInlineBadges();
            if (canPress && input.YDown && !input.ADown) ClickSprite(unlock);
        }

        private void Home(XboxInputState input, SmallGameMainMenu home)
        {
            var career = CareerUpgradeManager.Instance;
            if (Usable(career))
            {
                UpgradeTree(input, career);
                return;
            }
            var box = Ascension?.GetValue(home) as AscensionBox;
            var hud = PromptHUD.Instance;
            hud?.HideFocusFrame();
            hud?.BeginInlineBadges();
            if (Usable(box) && BoxOpen?.GetValue(box) is true)
            {
                var left = BoxLeft?.GetValue(box) as AscensionLevelButton;
                var right = BoxRight?.GetValue(box) as AscensionLevelButton;
                if (Usable(left)) hud?.PlaceInlineBadgeOnTransform(left.transform, XboxIcon.LT, BadgeAnchor.BottomLeft, 0f);
                if (Usable(right)) hud?.PlaceInlineBadgeOnTransform(right.transform, XboxIcon.RT, BadgeAnchor.BottomLeft, 0f);
                if (input.BDown) box.ToggleAscensionOpen();
                else if (input.LTDown) ClickSprite(left);
                else if (input.RTDown) ClickSprite(right);
            }
            if (PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy())
            {
                hud?.EndInlineBadges();
                return;
            }
            _items.Clear();
            AddControls<SmallGameMainMenuButton>(home);
            var selected = Navigate(input) as SmallGameMainMenuButton;
            hud?.EndInlineBadges();
            if (selected != null && (input.ADown || input.YDown))
            {
                Clear();
                ClickSprite(selected);
            }
        }

        public bool SmallGame(XboxInputState input)
        {
            var game = ActiveGame;
            if (!Usable(game)) return false;
            if (game is SmallGameMainMenu home)
            {
                Home(input, home);
                return true;
            }
            if (game is SmallGameCircleJudge) return false;
            if (game is SmallGameFishing && SceneObjectTracker.ActiveFishingRod != null &&
                ReflectionHelpers.IsFishingRunning(SceneObjectTracker.ActiveFishingRod))
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.ShowModeHintBanner(new PromptEntry(XboxIcon.A, "拉杆"), new PromptEntry(XboxIcon.B, "结束钓鱼"));
                if (input.BDown) ((SmallGameFishing)game).LeaveSmallGameInAdvance();
                return true;
            }
            _items.Clear();
            AddControls<Button>(game);
            AddControls<Toggle>(game);
            if (_items.Count == 0) return false;
            var selected = Navigate(input);
            if (input.ADown || input.YDown) Activate(selected);
            return true;
        }
    }
}
