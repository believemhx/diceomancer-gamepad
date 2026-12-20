using System;
using System.Collections.Generic;
using DG.Tweening;
using DiceomancerGamepad.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Utilities.Audio;

namespace DiceomancerGamepad.UI
{
    /// <summary>
    /// Vanilla parchment-card styled Mod Configuration panel matching Diceomancer's PauseMenu art style.
    /// Includes a header icon button (and Xbox Y shortcut) to toggle a visual Xbox Keybinding Preview page!
    /// </summary>
    public class ModSettingsMenu : MonoBehaviour
    {
        public static ModSettingsMenu Instance { get; private set; }

        public bool IsOpen { get; private set; }

        private GameObject _overlayRoot;
        private RectTransform _windowRect;
        private GameObject _settingsPage;
        private GameObject _keyPreviewPage;
        private bool _showingKeyPreview;
        private Action _refreshBattlePreview;
        private bool _uiBuilt;

        private TextMeshProUGUI _headerTitleTmp;
        private Text _headerTitleTxt;
        private TextMeshProUGUI _previewBtnTmp;
        private Text _previewBtnTxt;
        private Text _statusUnityText;
        private TextMeshProUGUI _statusTmpText;

        private readonly List<SettingRow> _rows = new List<SettingRow>();
        private int _selectedIndex;
        private float _statusRefreshTimer;

        private class SettingRow
        {
            public Image HighlightBg;
            public Action<int> OnGamepadAdjust; // -1 left, +1 right, 0 press A
            public Action RefreshVisual;
        }

        private void Awake()
        {
            Instance = this;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        }

        private void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene oldScene, UnityEngine.SceneManagement.Scene newScene)
        {
            if (IsOpen) Close();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F10))
            {
                Toggle();
            }
            else if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
            {
                if (_showingKeyPreview) SetShowingKeyPreview(false);
                else Close();
            }

            if (IsOpen)
            {
                _statusRefreshTimer -= Time.unscaledDeltaTime;
                if (_statusRefreshTimer <= 0f)
                {
                    _statusRefreshTimer = 0.4f;
                    RefreshStatusLine();
                }
            }
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open(bool openOnKeyPreview = false)
        {
            if (!_uiBuilt)
            {
                BuildUI();
                _uiBuilt = true;
            }

            IsOpen = true;
            _overlayRoot.SetActive(true);
            SetShowingKeyPreview(openOnKeyPreview, playSfx: false);
            RefreshAllRows();
            RefreshSelectionVisual();
            RefreshStatusLine();

            if (_windowRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_windowRect);
                _windowRect.DOKill();
                _windowRect.localScale = Vector3.one * 0.92f;
                _windowRect.DOScale(Vector3.one, 0.16f).SetUpdate(true).SetEase(Ease.OutBack);
            }

            AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _showingKeyPreview = false;
            if (_overlayRoot != null)
            {
                _overlayRoot.SetActive(false);
            }
            Plugin.Instance?.Config.Save();
            AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
        }

        public void ToggleKeyPreview()
        {
            SetShowingKeyPreview(!_showingKeyPreview, playSfx: true);
        }

        private void SetShowingKeyPreview(bool show, bool playSfx = true)
        {
            _showingKeyPreview = show;
            if (show) _refreshBattlePreview?.Invoke();
            if (_settingsPage != null) _settingsPage.SetActive(!show);
            if (_keyPreviewPage != null) _keyPreviewPage.SetActive(show);

            string title = show ? "Xbox 按键操作预览" : "手柄与增强设置";
            if (_headerTitleTmp != null) _headerTitleTmp.text = title;
            if (_headerTitleTxt != null) _headerTitleTxt.text = title;

            string btnLabel = show ? "返回设置" : "按键预览";
            if (_previewBtnTmp != null) _previewBtnTmp.text = btnLabel;
            if (_previewBtnTxt != null) _previewBtnTxt.text = btnLabel;

            if (_windowRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_windowRect);
            }

            if (playSfx)
            {
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
            }
        }

        public void HandleGamepadInput(XboxInputState input)
        {
            if (!IsOpen) return;

            if (input.XDown)
            {
                ToggleKeyPreview();
                return;
            }

            if (_showingKeyPreview)
            {
                if (input.BDown || input.ADown)
                {
                    SetShowingKeyPreview(false);
                }
                else if (input.YDown || input.MenuDown)
                {
                    if (input.MenuDown) input.ConsumeMenuHold();
                    Close();
                }

                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            if (input.BDown || input.YDown || input.MenuDown)
            {
                if (input.MenuDown) input.ConsumeMenuHold();
                Close();
                return;
            }

            if (input.NavPulse.y != 0 && _rows.Count > 0)
            {
                int delta = input.NavPulse.y > 0 ? -1 : 1;
                _selectedIndex = (_selectedIndex + delta + _rows.Count) % _rows.Count;
                RefreshSelectionVisual();
                AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
            }

            if (_rows.Count > 0)
            {
                var row = _rows[Mathf.Clamp(_selectedIndex, 0, _rows.Count - 1)];
                if (input.NavPulse.x != 0)
                {
                    row.OnGamepadAdjust?.Invoke(input.NavPulse.x);
                    row.RefreshVisual?.Invoke();
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
                else if (input.ADown)
                {
                    row.OnGamepadAdjust?.Invoke(0);
                    row.RefreshVisual?.Invoke();
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                }
            }

            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPadUD, "切换设置"),
                new PromptEntry(XboxIcon.DPadLR, "拖动滑条"),
                new PromptEntry(XboxIcon.A, "开关/确认"),
                new PromptEntry(XboxIcon.Y, "按键预览"),
                new PromptEntry(XboxIcon.B, "保存并关闭")
            );
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("DiceomancerModSettingsCanvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2600;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Backdrop (click outside card closes cleanly)
            _overlayRoot = new GameObject("VanillaSettingsOverlay");
            _overlayRoot.transform.SetParent(canvasGo.transform, false);
            StretchFull(_overlayRoot);

            var dimBg = _overlayRoot.AddComponent<Image>();
            dimBg.color = new Color(0.08f, 0.05f, 0.03f, 0.52f);

            var backdropBtn = _overlayRoot.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            // Center Vanilla Parchment Card Window
            var winGo = new GameObject("VanillaSettingsCard");
            winGo.transform.SetParent(_overlayRoot.transform, false);
            _windowRect = winGo.AddComponent<RectTransform>();
            _windowRect.anchorMin = new Vector2(0.5f, 0.5f);
            _windowRect.anchorMax = new Vector2(0.5f, 0.5f);
            _windowRect.pivot = new Vector2(0.5f, 0.5f);
            _windowRect.sizeDelta = new Vector2(760f, 820f);

            var cardImg = winGo.AddComponent<Image>();
            cardImg.sprite = VanillaArtFactory.GetVanillaCardSprite();
            cardImg.type = Image.Type.Sliced;
            cardImg.raycastTarget = true;

            var rootLayout = winGo.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(30, 30, 24, 22);
            rootLayout.spacing = 12f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            TMP_FontAsset tmpFont = ChineseFontHelper.GetTmpFont();
            Font unityFont = ChineseFontHelper.GetUnityFont();

            // 1. Draggable Header Banner + Key Preview Icon Button on right side
            BuildHeaderBanner(winGo.transform, tmpFont, unityFont);

            // Live Gamepad connection status line
            var statusGo = new GameObject("StatusLine");
            statusGo.transform.SetParent(winGo.transform, false);
            var stLe = statusGo.AddComponent<LayoutElement>();
            stLe.preferredHeight = 24f;
            stLe.minHeight = 24f;
            CreateStyledLabel(statusGo, "", tmpFont, unityFont, 17, VanillaArtFactory.MutedBrown, TextAlignmentOptions.Center, TextAnchor.MiddleCenter, out _statusTmpText, out _statusUnityText);

            // 2. Page A: Settings Page
            BuildSettingsPage(winGo.transform, tmpFont, unityFont);

            // 3. Page B: Visual Xbox Keybinding Preview Page
            _refreshBattlePreview = null;
            BuildKeyPreviewPage(winGo.transform, tmpFont, unityFont);

            // Footer hint
            var hintGo = new GameObject("FooterHint");
            hintGo.transform.SetParent(winGo.transform, false);
            var hLe = hintGo.AddComponent<LayoutElement>();
            hLe.preferredHeight = 22f;
            hLe.minHeight = 22f;
            CreateStyledLabel(hintGo, "按住标题栏可拖动窗口 · F10 / 手柄 LB+Menu 开关 · 手柄 X 切换按键预览 · Y 保存关闭", tmpFont, unityFont, 15, VanillaArtFactory.MutedBrown, TextAlignmentOptions.Center, TextAnchor.MiddleCenter);

            _keyPreviewPage.SetActive(false);
            _overlayRoot.SetActive(false);
        }

        private void BuildHeaderBanner(Transform parent, TMP_FontAsset tmpFont, Font unityFont)
        {
            var headerGo = new GameObject("HeaderBanner");
            headerGo.transform.SetParent(parent, false);
            var headerLe = headerGo.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 64f;
            headerLe.minHeight = 64f;

            var headerImg = headerGo.AddComponent<Image>();
            headerImg.sprite = VanillaArtFactory.GetVanillaHeaderBannerSprite();
            headerImg.type = Image.Type.Sliced;

            var drag = headerGo.AddComponent<WindowDragHandle>();
            drag.TargetWindow = _windowRect;

            // Title text centered
            var headerTextGo = new GameObject("HeaderTitle");
            headerTextGo.transform.SetParent(headerGo.transform, false);
            StretchFull(headerTextGo);
            CreateStyledLabel(headerTextGo, "手柄与增强设置", tmpFont, unityFont, 29, VanillaArtFactory.InkDark, TextAlignmentOptions.Center, TextAnchor.MiddleCenter, out _headerTitleTmp, out _headerTitleTxt);

            // Keybinding Preview Icon Button anchored to right edge of Header Banner!
            var previewBtnGo = new GameObject("KeyPreviewIconButton");
            previewBtnGo.transform.SetParent(headerGo.transform, false);
            var pbRt = previewBtnGo.AddComponent<RectTransform>();
            pbRt.anchorMin = new Vector2(1f, 0.5f);
            pbRt.anchorMax = new Vector2(1f, 0.5f);
            pbRt.pivot = new Vector2(1f, 0.5f);
            pbRt.anchoredPosition = new Vector2(-10f, 0f);
            pbRt.sizeDelta = new Vector2(146f, 44f);

            var pbBg = previewBtnGo.AddComponent<Image>();
            pbBg.sprite = VanillaArtFactory.GetVanillaPillButtonSprite(false);
            pbBg.type = Image.Type.Sliced;

            var pbBtn = previewBtnGo.AddComponent<Button>();
            pbBtn.targetGraphic = pbBg;
            pbBtn.transition = Selectable.Transition.SpriteSwap;
            pbBtn.spriteState = new SpriteState
            {
                highlightedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true),
                pressedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true),
                selectedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true)
            };
            pbBtn.onClick.AddListener(ToggleKeyPreview);

            var pbLayout = previewBtnGo.AddComponent<HorizontalLayoutGroup>();
            pbLayout.padding = new RectOffset(10, 10, 4, 4);
            pbLayout.spacing = 6f;
            pbLayout.childAlignment = TextAnchor.MiddleCenter;
            pbLayout.childControlWidth = true;
            pbLayout.childControlHeight = true;
            pbLayout.childForceExpandWidth = false;
            pbLayout.childForceExpandHeight = false;

            // Xbox [X] badge inside the header button to indicate X toggles key preview
            var iconGo = new GameObject("XboxXIcon");
            iconGo.transform.SetParent(previewBtnGo.transform, false);
            var iconLe = iconGo.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 26f;
            iconLe.preferredHeight = 26f;
            var iconImg = iconGo.AddComponent<Image>();
            iconImg.sprite = XboxIconFactory.GetIcon(XboxIcon.X);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var lblGo = new GameObject("BtnLabel");
            lblGo.transform.SetParent(previewBtnGo.transform, false);
            var lblLe = lblGo.AddComponent<LayoutElement>();
            lblLe.flexibleWidth = 1f;
            lblLe.preferredHeight = 28f;
            CreateStyledLabel(lblGo, "按键预览", tmpFont, unityFont, 17, VanillaArtFactory.InkDark, TextAlignmentOptions.Center, TextAnchor.MiddleCenter, out _previewBtnTmp, out _previewBtnTxt);
        }

        private void BuildSettingsPage(Transform parent, TMP_FontAsset tmpFont, Font unityFont)
        {
            _settingsPage = new GameObject("SettingsPage");
            _settingsPage.transform.SetParent(parent, false);
            var le = _settingsPage.AddComponent<LayoutElement>();
            le.flexibleHeight = 1f;

            var v = _settingsPage.AddComponent<VerticalLayoutGroup>();
            v.spacing = 12f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            // Sub-Card A: Toggle Options
            Transform togglesPanel = CreatePeachSubPanel(_settingsPage.transform, 338f);
            togglesPanel.GetComponent<VerticalLayoutGroup>().spacing = 2f;
            AddToggleRow(togglesPanel, tmpFont, unityFont, "启用 Xbox 手柄操作", () => ModConfig.EnableGamepad.Value, vVal => ModConfig.EnableGamepad.Value = vVal);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "显示 Xbox 按键图标提示", () => ModConfig.ShowButtonPrompts.Value, vVal => ModConfig.ShowButtonPrompts.Value = vVal);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "锁定背景防画面飘移（关闭视差晃动）", () => ModConfig.DisableBackgroundParallax.Value, vVal => ModConfig.DisableBackgroundParallax.Value = vVal);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "窗口切后台自动静音", () => ModConfig.EnableBackgroundMute.Value, vVal => ModConfig.EnableBackgroundMute.Value = vVal);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "启用快捷 SL（F9 重战 / F8 重选点）", () => ModConfig.EnableQuickSL.Value, vVal => ModConfig.EnableQuickSL.Value = vVal);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "高难度 SL 跳过官方诅咒卡", () => ModConfig.BypassSaveLoadCurse.Value, vVal => ModConfig.BypassSaveLoadCurse.Value = vVal);
            AddBindingRow(togglesPanel, tmpFont, unityFont, "转法力按键", true);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "转法力需长按 0.35 秒", () => ModConfig.RequireHoldToConvertMana.Value, vVal => ModConfig.RequireHoldToConvertMana.Value = vVal);
            AddBindingRow(togglesPanel, tmpFont, unityFont, "结束回合按键", false);
            AddToggleRow(togglesPanel, tmpFont, unityFont, "结束回合需长按 0.5 秒", () => ModConfig.RequireHoldToEndTurn.Value, vVal => ModConfig.RequireHoldToEndTurn.Value = vVal);

            // Sub-Card B: Draggable Sliders
            Transform slidersPanel = CreatePeachSubPanel(_settingsPage.transform, 178f);
            AddSliderRow(slidersPanel, tmpFont, unityFont, "摇杆死区", () => ModConfig.StickDeadzone.Value, vVal => ModConfig.StickDeadzone.Value = vVal, 0.10f, 0.60f, 0.04f, "0.00");
            AddSliderRow(slidersPanel, tmpFont, unityFont, "右摇杆指针速度", () => ModConfig.VirtualCursorSpeed.Value, vVal => ModConfig.VirtualCursorSpeed.Value = vVal, 400f, 2000f, 100f, "0");
            AddSliderRow(slidersPanel, tmpFont, unityFont, "手柄 SL 长按时长(秒)", () => ModConfig.QuickSLGamepadHoldSeconds.Value, vVal => ModConfig.QuickSLGamepadHoldSeconds.Value = vVal, 0.25f, 1.50f, 0.10f, "0.00");

            // Bottom Action Buttons Row
            var btnRow = new GameObject("BottomButtonsRow");
            btnRow.transform.SetParent(_settingsPage.transform, false);
            var btnRowLe = btnRow.AddComponent<LayoutElement>();
            btnRowLe.preferredHeight = 50f;
            btnRowLe.minHeight = 50f;
            var h = btnRow.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;

            AddPillButton(btnRow.transform, tmpFont, unityFont, "重开本场 SL", () =>
            {
                Close();
                QuickSLModule.Instance?.TryQuickSL(QuickSLMode.RestartCurrentNode);
            });
            AddPillButton(btnRow.transform, tmpFont, unityFont, "重选地图节点", () =>
            {
                Close();
                QuickSLModule.Instance?.TryQuickSL(QuickSLMode.ReturnToMap);
            });
            AddPillButton(btnRow.transform, tmpFont, unityFont, "恢复默认", ResetDefaults);
            AddPillButton(btnRow.transform, tmpFont, unityFont, "保存关闭", Close, XboxIcon.Y);
        }

        private void BuildKeyPreviewPage(Transform parent, TMP_FontAsset tmpFont, Font unityFont)
        {
            _keyPreviewPage = new GameObject("KeyPreviewPage");
            _keyPreviewPage.transform.SetParent(parent, false);
            var le = _keyPreviewPage.AddComponent<LayoutElement>();
            le.flexibleHeight = 1f;

            var v = _keyPreviewPage.AddComponent<VerticalLayoutGroup>();
            v.spacing = 10f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            // Group 1: LB Function Modifier Combos (Hold LB to view live overlay & on-screen badges!)
            BuildBindingSection(_keyPreviewPage.transform, tmpFont, unityFont, "LB 功能键组合（按住 LB 在对应图标浮现按键提示）", 166f, new[]
            {
                (XboxIcon.DPad, "LB + 方向键/左摇杆：选左上宝物(A使用)"),
                (XboxIcon.Y, "LB + Y：直开「至尊骰」改数字"),
                (XboxIcon.View, "LB + View：打开 / 关闭大地图"),
                (XboxIcon.X, "LB + X：查看完整牌库"),
                (XboxIcon.A, "LB + A：打开图鉴 / 使用选中宝物"),
                (XboxIcon.RB, "LB + 长按 RB：极速重开本场 SL"),
                (XboxIcon.LT, "LB + 长按 LT：SL 并返回地图"),
                (XboxIcon.Menu, "LB + Menu：打开 / 关闭本设置")
            });

            // Group 2: Battle Controls
            BuildBindingSection(_keyPreviewPage.transform, tmpFont, unityFont, "战斗核心操作", 166f, new[]
            {
                (XboxIcon.DPad, "左右切牌 / 长按上看 Buff（左右切，B 或下返回）"),
                (XboxIcon.A, "打出卡牌 / 激活遗物 / 点选"),
                (XboxIcon.X, "转法力"),
                (XboxIcon.LT, "循环切区：手牌 → 主动宝物 → 查敌人/遗物"),
                (XboxIcon.RT, "结束回合"),
                (XboxIcon.View, "短按看抽牌堆 / 长按看完整牌库"),
                (XboxIcon.RB, "弃牌堆 / 选牌按住看升级 / 改数拉牌"),
                (XboxIcon.Y, "全局确认（瞄准/选牌提交/战利品继续）")
            });

            // Group 3: Dice Alter, Map, Store & Virtual Cursor
            BuildBindingSection(_keyPreviewPage.transform, tmpFont, unityFont, "菜单 / 地图 / 商店 / 选牌 / 指针", 166f, new[]
            {
                (XboxIcon.Menu, "短按打开设置 / 长按查看大地图"),
                (XboxIcon.View, "非战斗短按直接查看完整牌库"),
                (XboxIcon.DPad, "数字 / 路线 / 商品 / 选牌 / 图鉴"),
                (XboxIcon.A, "修改数字 / 前往 / 购买 / 勾选卡牌"),
                (XboxIcon.Y, "确认提交 / 解锁升级 / 战利品继续"),
                (XboxIcon.X, "改数设置 / 休整 / 刷新 / 查原卡"),
                (XboxIcon.LS, "按下锁定 / 解锁详情悬浮窗"),
                (XboxIcon.RS, "右摇杆呼出虚拟指针（瞄准时切敌人）")
            });

            // Bottom return button
            var backRow = new GameObject("PreviewBackRow");
            backRow.transform.SetParent(_keyPreviewPage.transform, false);
            var backLe = backRow.AddComponent<LayoutElement>();
            backLe.preferredHeight = 48f;
            backLe.minHeight = 48f;

            var backLayout = backRow.AddComponent<HorizontalLayoutGroup>();
            backLayout.padding = new RectOffset(170, 170, 0, 0);
            backLayout.childAlignment = TextAnchor.MiddleCenter;
            backLayout.childControlWidth = true;
            backLayout.childControlHeight = true;
            backLayout.childForceExpandWidth = true;

            CreateSimplePillButton(backRow.transform, tmpFont, unityFont, "返回设置 (B / X)", () => SetShowingKeyPreview(false), XboxIcon.B);
        }

        private void BuildBindingSection(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string sectionTitle, float height, (XboxIcon icon, string desc)[] items)
        {
            var panel = new GameObject("BindingSection_" + sectionTitle);
            panel.transform.SetParent(parent, false);
            var le = panel.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            var img = panel.AddComponent<Image>();
            img.sprite = VanillaArtFactory.GetVanillaSubPanelSprite();
            img.type = Image.Type.Sliced;

            var v = panel.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(16, 16, 8, 8);
            v.spacing = 6f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            // Section Title
            var titleGo = new GameObject("SectionTitle");
            titleGo.transform.SetParent(panel.transform, false);
            var tLe = titleGo.AddComponent<LayoutElement>();
            tLe.preferredHeight = 24f;
            tLe.minHeight = 24f;
            CreateStyledLabel(titleGo, sectionTitle, tmpFont, unityFont, 18, VanillaArtFactory.AccentOrange, TextAlignmentOptions.MidlineLeft, TextAnchor.MiddleLeft);

            // 2-column grid of Xbox icon + description
            var gridGo = new GameObject("Grid");
            gridGo.transform.SetParent(panel.transform, false);
            var gLe = gridGo.AddComponent<LayoutElement>();
            gLe.flexibleHeight = 1f;

            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.cellSize = new Vector2(326f, 26f);
            grid.spacing = new Vector2(12f, 4f);
            grid.childAlignment = TextAnchor.UpperLeft;

            foreach (var (icon, desc) in items)
            {
                var cell = new GameObject("Cell");
                cell.transform.SetParent(gridGo.transform, false);

                var h = cell.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 8f;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.childControlWidth = true;
                h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;

                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(cell.transform, false);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.sprite = XboxIconFactory.GetIcon(icon);
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                bool isWide = icon == XboxIcon.LB || icon == XboxIcon.RB || icon == XboxIcon.LT || icon == XboxIcon.RT;
                var iLe = iconGo.AddComponent<LayoutElement>();
                iLe.preferredWidth = isWide ? 38f : 24f;
                iLe.preferredHeight = 24f;

                var txtGo = new GameObject("Desc");
                txtGo.transform.SetParent(cell.transform, false);
                var dLe = txtGo.AddComponent<LayoutElement>();
                dLe.flexibleWidth = 1f;
                dLe.preferredHeight = 24f;
                CreateStyledLabel(txtGo, desc, tmpFont, unityFont, 16, VanillaArtFactory.InkDark, TextAlignmentOptions.MidlineLeft, TextAnchor.MiddleLeft, out var tmp, out var txt);
                if (desc == "转法力" || desc == "结束回合")
                {
                    bool mana = desc == "转法力";
                    _refreshBattlePreview += () =>
                    {
                        var key = (XboxIcon)(mana ? ModConfig.ManaButton.Value : ModConfig.EndTurnButton.Value);
                        bool hold = mana ? ModConfig.RequireHoldToConvertMana.Value : ModConfig.RequireHoldToEndTurn.Value;
                        iconImg.sprite = XboxIconFactory.GetIcon(key);
                        iLe.preferredWidth = key == XboxIcon.RT ? 38f : 24f;
                        string value = (hold ? (mana ? "长按 0.35 秒 " : "长按 0.5 秒 ") : "短按 ") + desc;
                        if (tmp != null) tmp.text = value;
                        if (txt != null) txt.text = value;
                    };
                }
            }
        }

        private Transform CreatePeachSubPanel(Transform parent, float height)
        {
            var go = new GameObject("PeachSubPanel");
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            var img = go.AddComponent<Image>();
            img.sprite = VanillaArtFactory.GetVanillaSubPanelSprite();
            img.type = Image.Type.Sliced;

            var v = go.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(18, 18, 12, 12);
            v.spacing = 6f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = true;

            return go.transform;
        }

        private void AddBindingRow(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string label, bool mana)
        {
            int index = _rows.Count;
            var row = new GameObject("Binding_" + index, typeof(RectTransform));
            row.transform.SetParent(parent, false);
            row.AddComponent<LayoutElement>().preferredHeight = 29f;
            var bg = row.AddComponent<Image>();
            bg.color = Color.clear;
            var text = new GameObject("Label", typeof(RectTransform));
            text.transform.SetParent(row.transform, false);
            StretchFull(text);
            CreateStyledLabel(text, label + "（左右切换）", tmpFont, unityFont, 20, VanillaArtFactory.InkDark,
                TextAlignmentOptions.MidlineLeft, TextAnchor.MiddleLeft);
            var icon = new GameObject("Key", typeof(RectTransform)).AddComponent<Image>();
            icon.transform.SetParent(row.transform, false);
            icon.preserveAspect = true;
            var rect = icon.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(44f, 26f);
            rect.anchoredPosition = new Vector2(-32f, 0f);
            void Refresh() => icon.sprite = XboxIconFactory.GetIcon((XboxIcon)(mana ? ModConfig.ManaButton.Value : ModConfig.EndTurnButton.Value));
            void Change(int dir)
            {
                ModConfig.CycleBattleButton(mana, dir);
                Refresh();
            }
            var button = row.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                _selectedIndex = index;
                Change(1);
                RefreshSelectionVisual();
            });
            _rows.Add(new SettingRow { HighlightBg = bg, RefreshVisual = Refresh, OnGamepadAdjust = Change });
        }

        private void AddToggleRow(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string label, Func<bool> getter, Action<bool> setter)
        {
            int idx = _rows.Count;
            var rowGo = new GameObject($"ToggleRow_{idx}");
            rowGo.transform.SetParent(parent, false);

            var bg = rowGo.AddComponent<Image>();
            bg.color = Color.clear;

            var h = rowGo.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 10, 0, 0);
            h.spacing = 12f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(rowGo.transform, false);
            var labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.flexibleWidth = 1f;
            labelLe.preferredHeight = 28f;
            CreateStyledLabel(labelGo, label, tmpFont, unityFont, 21, VanillaArtFactory.InkDark, TextAlignmentOptions.MidlineLeft, TextAnchor.MiddleLeft);

            var checkGo = new GameObject("Checkbox");
            checkGo.transform.SetParent(rowGo.transform, false);
            var checkLe = checkGo.AddComponent<LayoutElement>();
            checkLe.preferredWidth = 34f;
            checkLe.preferredHeight = 28f;
            var checkImg = checkGo.AddComponent<Image>();
            checkImg.preserveAspect = true;

            Action refresh = () => checkImg.sprite = VanillaArtFactory.GetVanillaCheckboxSprite(getter());

            var btn = rowGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                _selectedIndex = idx;
                setter(!getter());
                refresh();
                RefreshSelectionVisual();
                AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
            });

            _rows.Add(new SettingRow
            {
                HighlightBg = bg,
                RefreshVisual = refresh,
                OnGamepadAdjust = dir =>
                {
                    setter(!getter());
                    refresh();
                }
            });
        }

        private void AddSliderRow(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string label, Func<float> getter, Action<float> setter, float min, float max, float step, string fmt)
        {
            int idx = _rows.Count;
            var rowGo = new GameObject($"SliderRow_{idx}");
            rowGo.transform.SetParent(parent, false);

            var bg = rowGo.AddComponent<Image>();
            bg.color = Color.clear;

            var h = rowGo.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 10, 2, 2);
            h.spacing = 14f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(rowGo.transform, false);
            var labelLe = labelGo.AddComponent<LayoutElement>();
            labelLe.preferredWidth = 220f;
            labelLe.preferredHeight = 34f;
            CreateStyledLabel(labelGo, label, tmpFont, unityFont, 20, VanillaArtFactory.InkDark, TextAlignmentOptions.MidlineLeft, TextAnchor.MiddleLeft);

            var sliderGo = new GameObject("Slider");
            sliderGo.transform.SetParent(rowGo.transform, false);
            var sliderLe = sliderGo.AddComponent<LayoutElement>();
            sliderLe.flexibleWidth = 1f;
            sliderLe.preferredHeight = 32f;

            var slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.direction = Slider.Direction.LeftToRight;

            var trackGo = new GameObject("Background");
            trackGo.transform.SetParent(sliderGo.transform, false);
            var trackRect = trackGo.AddComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0f, 0.25f);
            trackRect.anchorMax = new Vector2(1f, 0.75f);
            trackRect.offsetMin = Vector2.zero;
            trackRect.offsetMax = Vector2.zero;
            var trackImg = trackGo.AddComponent<Image>();
            trackImg.sprite = VanillaArtFactory.GetVanillaSliderTrackSprite();
            trackImg.type = Image.Type.Sliced;

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderGo.transform, false);
            var faRect = fillArea.AddComponent<RectTransform>();
            faRect.anchorMin = new Vector2(0f, 0.25f);
            faRect.anchorMax = new Vector2(1f, 0.75f);
            faRect.offsetMin = new Vector2(4f, 0f);
            faRect.offsetMax = new Vector2(-4f, 0f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = VanillaArtFactory.GetVanillaSliderFillSprite();
            fillImg.type = Image.Type.Sliced;

            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderGo.transform, false);
            var haRect = handleArea.AddComponent<RectTransform>();
            haRect.anchorMin = Vector2.zero;
            haRect.anchorMax = Vector2.one;
            haRect.offsetMin = new Vector2(14f, 0f);
            haRect.offsetMax = new Vector2(-14f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(handleArea.transform, false);
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(30f, 30f);
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.sprite = VanillaArtFactory.GetVanillaSliderKnobSprite();
            handleImg.preserveAspect = true;

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;

            var valGo = new GameObject("Value");
            valGo.transform.SetParent(rowGo.transform, false);
            var valLe = valGo.AddComponent<LayoutElement>();
            valLe.preferredWidth = 68f;
            valLe.preferredHeight = 34f;
            CreateStyledLabel(valGo, "", tmpFont, unityFont, 20, VanillaArtFactory.AccentOrange, TextAlignmentOptions.MidlineRight, TextAnchor.MiddleRight, out var valTmp, out var valTxt);

            Action<float> updateReadout = v =>
            {
                string s = v.ToString(fmt);
                if (valTmp != null) valTmp.text = s;
                if (valTxt != null) valTxt.text = s;
            };

            slider.onValueChanged.AddListener(v =>
            {
                float snapped = Mathf.Clamp(Mathf.Round(v / (step * 0.5f)) * (step * 0.5f), min, max);
                setter(snapped);
                updateReadout(snapped);
                _selectedIndex = idx;
                RefreshSelectionVisual();
            });

            Action refresh = () =>
            {
                float cur = Mathf.Clamp(getter(), min, max);
                slider.SetValueWithoutNotify(cur);
                updateReadout(cur);
            };

            _rows.Add(new SettingRow
            {
                HighlightBg = bg,
                RefreshVisual = refresh,
                OnGamepadAdjust = dir =>
                {
                    int d = dir == 0 ? 1 : dir;
                    float next = Mathf.Clamp(getter() + d * step, min, max);
                    setter(next);
                    refresh();
                }
            });
        }

        private void AddPillButton(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string text, Action onClick, XboxIcon? icon = null)
        {
            int idx = _rows.Count;
            Image img = CreateSimplePillButton(parent, tmpFont, unityFont, text, () =>
            {
                _selectedIndex = idx;
                onClick?.Invoke();
            }, icon);

            _rows.Add(new SettingRow
            {
                HighlightBg = img,
                RefreshVisual = () => { },
                OnGamepadAdjust = dir =>
                {
                    if (dir == 0) onClick?.Invoke();
                }
            });
        }

        private static Image CreateSimplePillButton(Transform parent, TMP_FontAsset tmpFont, Font unityFont, string text, Action onClick, XboxIcon? icon = null)
        {
            var go = new GameObject("PillBtn_" + text);
            go.transform.SetParent(parent, false);

            var img = go.AddComponent<Image>();
            img.sprite = VanillaArtFactory.GetVanillaPillButtonSprite(false);
            img.type = Image.Type.Sliced;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
            {
                highlightedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true),
                pressedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true),
                selectedSprite = VanillaArtFactory.GetVanillaPillButtonSprite(true)
            };
            btn.onClick.AddListener(() => onClick?.Invoke());

            if (icon.HasValue)
            {
                var h = go.AddComponent<HorizontalLayoutGroup>();
                h.padding = new RectOffset(12, 12, 4, 4);
                h.spacing = 6f;
                h.childAlignment = TextAnchor.MiddleCenter;
                h.childControlWidth = true;
                h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;

                var iconGo = new GameObject("BtnIcon");
                iconGo.transform.SetParent(go.transform, false);
                var iLe = iconGo.AddComponent<LayoutElement>();
                iLe.preferredWidth = 24f;
                iLe.preferredHeight = 24f;
                var iImg = iconGo.AddComponent<Image>();
                iImg.sprite = XboxIconFactory.GetIcon(icon.Value);
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;

                var txtGo = new GameObject("Text");
                txtGo.transform.SetParent(go.transform, false);
                var tLe = txtGo.AddComponent<LayoutElement>();
                tLe.preferredHeight = 28f;
                CreateStyledLabel(txtGo, text, tmpFont, unityFont, 19, VanillaArtFactory.InkDark, TextAlignmentOptions.Center, TextAnchor.MiddleCenter);
            }
            else
            {
                var txtGo = new GameObject("Text");
                txtGo.transform.SetParent(go.transform, false);
                StretchFull(txtGo);
                CreateStyledLabel(txtGo, text, tmpFont, unityFont, 19, VanillaArtFactory.InkDark, TextAlignmentOptions.Center, TextAnchor.MiddleCenter);
            }
            return img;
        }

        private void ResetDefaults()
        {
            ModConfig.EnableGamepad.Value = true;
            ModConfig.ShowButtonPrompts.Value = true;
            ModConfig.DisableBackgroundParallax.Value = true;
            ModConfig.EnableBackgroundMute.Value = true;
            ModConfig.EnableQuickSL.Value = true;
            ModConfig.BypassSaveLoadCurse.Value = false;
            ModConfig.ManaButton.Value = BattleKey.X;
            ModConfig.EndTurnButton.Value = BattleKey.RT;
            ModConfig.RequireHoldToConvertMana.Value = false;
            ModConfig.RequireHoldToEndTurn.Value = false;
            ModConfig.StickDeadzone.Value = 0.32f;
            ModConfig.VirtualCursorSpeed.Value = 1050f;
            ModConfig.QuickSLGamepadHoldSeconds.Value = 0.55f;
            RefreshAllRows();
            PromptHUD.Instance?.ShowToast("已恢复默认设置", 1.5f);
            AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
        }

        private void RefreshAllRows()
        {
            foreach (var row in _rows) row.RefreshVisual?.Invoke();
        }

        private void RefreshSelectionVisual()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                var bg = _rows[i].HighlightBg;
                if (bg == null) continue;
                bool isPillBtn = bg.sprite != null;
                bool sel = i == _selectedIndex;

                if (isPillBtn)
                {
                    bg.sprite = VanillaArtFactory.GetVanillaPillButtonSprite(sel);
                }
                else
                {
                    bg.color = sel ? new Color(0.95f, 0.60f, 0.14f, 0.24f) : Color.clear;
                }
            }
        }

        private void RefreshStatusLine()
        {
            var state = Navigation.GamepadCoordinator.Instance?.InputState;
            bool connected = state != null && state.Connected;
            string name = connected ? state.ConnectedDeviceName : "";

            if (!connected)
            {
                Gamepad gp = Gamepad.current ?? (Gamepad.all.Count > 0 ? Gamepad.all[0] : null);
                if (gp != null)
                {
                    connected = true;
                    name = gp.displayName;
                }
            }

            string msg = connected
                ? $"手柄已连接：{name}"
                : "未检测到手柄（请连接 Xbox 手柄并关闭 Steam 输入）";
            Color col = connected ? new Color(0.18f, 0.55f, 0.22f, 1f) : VanillaArtFactory.AccentOrange;

            if (_statusTmpText != null)
            {
                _statusTmpText.text = msg;
                _statusTmpText.color = col;
            }
            if (_statusUnityText != null)
            {
                _statusUnityText.text = msg;
                _statusUnityText.color = col;
            }
        }

        private static void StretchFull(GameObject go)
        {
            var rt = go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void CreateStyledLabel(GameObject go, string content, TMP_FontAsset tmpFont, Font unityFont, int size, Color color, TextAlignmentOptions tmpAlign, TextAnchor uAlign)
        {
            CreateStyledLabel(go, content, tmpFont, unityFont, size, color, tmpAlign, uAlign, out _, out _);
        }

        private static void CreateStyledLabel(GameObject go, string content, TMP_FontAsset tmpFont, Font unityFont, int size, Color color, TextAlignmentOptions tmpAlign, TextAnchor uAlign, out TextMeshProUGUI tmpOut, out Text txtOut)
        {
            tmpOut = null;
            txtOut = null;
            if (tmpFont != null)
            {
                var tmp = go.AddComponent<TextMeshProUGUI>();
                tmp.font = tmpFont;
                tmp.fontSize = size;
                tmp.text = content;
                tmp.color = color;
                tmp.alignment = tmpAlign;
                tmp.raycastTarget = false;
                tmpOut = tmp;
            }
            else
            {
                var txt = go.AddComponent<Text>();
                txt.font = unityFont;
                txt.fontSize = size;
                txt.fontStyle = FontStyle.Bold;
                txt.text = content;
                txt.color = color;
                txt.alignment = uAlign;
                txt.raycastTarget = false;
                txtOut = txt;
            }
        }
    }

    public class WindowDragHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public RectTransform TargetWindow;
        private Vector2 _dragOffset;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                TargetWindow.parent as RectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPointer);
            _dragOffset = TargetWindow.anchoredPosition - localPointer;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                TargetWindow.parent as RectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPointer))
            {
                TargetWindow.anchoredPosition = localPointer + _dragOffset;
            }
        }
    }
}
