using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceomancerGamepad.UI
{
    public struct PromptEntry
    {
        public XboxIcon Icon;
        public string Label;

        public PromptEntry(XboxIcon icon, string label)
        {
            Icon = icon;
            Label = label;
        }
    }

    /// <summary>
    /// Clutter-free Xbox HUD:
    /// - NO bottom bar obstructing hand cards!
    /// - Floating top-of-card action pill (e.g. [A] 出牌  [X] 转法力 above the focused card)
    /// - On-demand LB Function Layer overlay (shown cleanly near top-center only while holding LB)
    /// - Tiny unobtrusive [LB] 功能键 indicator in top-right corner
    /// - 360° Radial Hold-Charge Ring for every hold-to-trigger action (LB+RB, LB+LT, RT hold)
    /// - Golden focus highlight frame & inline world badges
    /// </summary>
    public class PromptHUD : MonoBehaviour
    {
        public static PromptHUD Instance { get; private set; }

        private Canvas _canvas;
        private RectTransform _canvasRect;
        private bool _promptsVisible;

        // 1. On-demand LB Function Layer Overlay (top-center, ONLY shown while holding LB)
        private CanvasGroup _lbOverlayGroup;
        private RectTransform _lbOverlayContainer;
        private readonly List<GameObject> _lbItems = new List<GameObject>();
        private PromptEntry[] _lastLBPrompts = System.Array.Empty<PromptEntry>();
        private bool _lbOverlayOpen;

        // 1b. Contextual Mode Hint Banner (parchment ribbon anchored cleanly above Mana bar in battle!)
        private CanvasGroup _modeHintGroup;
        private RectTransform _modeHintContainer;
        private readonly List<GameObject> _modeHintItems = new List<GameObject>();
        private PromptEntry[] _lastModeHintPrompts = System.Array.Empty<PromptEntry>();
        private bool _modeHintOpen;
        private Vector2 _modeHintTargetPos;
        private bool _modeHintHasPos;

        // 2. Tiny subtle [LB] 功能键 hint badge in top-right corner (never blocks cards!)
        private CanvasGroup _cornerHintGroup;

        // 3. Floating Card-Top Action Pill (e.g. [A] 出牌  [X] 转法力 right above focused card)
        private RectTransform _cardTopPill;
        private RectTransform _cardTopContent;
        private readonly List<GameObject> _cardTopItems = new List<GameObject>();
        private PromptEntry[] _lastCardTopPrompts = System.Array.Empty<PromptEntry>();
        private bool _cardTopActive;
        private Vector2 _cardTopTargetPos;

        // 4. Focus Highlight Frame
        private RectTransform _focusFrame;
        private Image _focusFrameImage;
        private RectTransform _focusBadge;
        private Image _focusBadgeIcon;
        private bool _focusActive;
        private Vector2 _focusTargetPos;
        private Vector2 _focusTargetSize;

        // 5. Inline World/UI Key Badges
        private readonly List<InlineBadgeSlot> _inlineBadges = new List<InlineBadgeSlot>();
        private int _usedInlineBadges;

        // 6. 360° Radial Hold-Charge Ring
        private GameObject _holdRingRoot;
        private RectTransform _holdRingRect;
        private Image _holdRingFill;
        private Image _holdRingCenterIcon;
        private Text _holdRingLabel;
        private bool _holdRingActive;

        // 7. Virtual Cursor Reticle
        private RectTransform _cursorReticle;

        // 8. Top-Center Toast Notification
        private GameObject _toastObj;
        private Text _toastText;
        private float _toastTimer;

        private class InlineBadgeSlot
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Icon;
        }

        private void Awake()
        {
            Instance = this;
            BuildCanvas();
        }

        private void BuildCanvas()
        {
            var go = new GameObject("DiceomancerGamepadHUDCanvas");
            go.transform.SetParent(transform, false);

            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 2500;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasRect = go.GetComponent<RectTransform>();

            BuildLBFunctionOverlay(go.transform);
            BuildModeHintBanner(go.transform);
            BuildCornerLBHint(go.transform);
            BuildCardTopPill(go.transform);
            BuildFocusFrame(go.transform);
            BuildInlineBadges(go.transform);
            BuildRadialHoldRing(go.transform);
            BuildToast(go.transform);
            BuildCursorReticle(go.transform);
        }

        private void BuildLBFunctionOverlay(Transform parent)
        {
            var barGo = new GameObject("LBFunctionOverlay");
            barGo.transform.SetParent(parent, false);
            var rect = barGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -86f);

            var bg = barGo.AddComponent<Image>();
            bg.sprite = VanillaArtFactory.GetVanillaPromptRibbonSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var shadow = barGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.45f);
            shadow.effectDistance = new Vector2(0f, -4f);

            _lbOverlayGroup = barGo.AddComponent<CanvasGroup>();
            _lbOverlayGroup.blocksRaycasts = false;
            _lbOverlayGroup.interactable = false;
            _lbOverlayGroup.alpha = 0f;

            var layout = barGo.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 10, 10);
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = barGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _lbOverlayContainer = rect;
        }

        private void BuildModeHintBanner(Transform parent)
        {
            var barGo = new GameObject("ModeHintBanner");
            barGo.transform.SetParent(parent, false);
            var rect = barGo.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(960f, 160f);

            var bg = barGo.AddComponent<Image>();
            bg.sprite = VanillaArtFactory.GetVanillaPromptRibbonSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var shadow = barGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.48f);
            shadow.effectDistance = new Vector2(0f, -4f);

            _modeHintGroup = barGo.AddComponent<CanvasGroup>();
            _modeHintGroup.blocksRaycasts = false;
            _modeHintGroup.interactable = false;
            _modeHintGroup.alpha = 0f;

            var layout = barGo.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 10, 10);
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = barGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _modeHintContainer = rect;
        }

        private void BuildCornerLBHint(Transform parent)
        {
            var go = new GameObject("CornerLBHint");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-18f, -16f);

            var bg = go.AddComponent<Image>();
            bg.sprite = VanillaArtFactory.GetVanillaPromptRibbonSprite();
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.92f);
            bg.raycastTarget = false;

            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -3f);

            _cornerHintGroup = go.AddComponent<CanvasGroup>();
            _cornerHintGroup.blocksRaycasts = false;
            _cornerHintGroup.interactable = false;
            _cornerHintGroup.alpha = 0f;

            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 16, 6, 6);
            h.spacing = 7f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;

            var fitter = go.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(go.transform, false);
            var img = iconGo.AddComponent<Image>();
            img.sprite = XboxIconFactory.GetIcon(XboxIcon.LB);
            img.preserveAspect = true;
            img.raycastTarget = false;
            var ile = iconGo.AddComponent<LayoutElement>();
            ile.preferredWidth = 38f;
            ile.preferredHeight = 24f;

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(go.transform, false);
            var txt = txtGo.AddComponent<Text>();
            txt.font = ChineseFontHelper.GetUnityFont();
            txt.fontSize = 17;
            txt.fontStyle = FontStyle.Bold;
            txt.text = "按住功能键";
            txt.color = VanillaArtFactory.InkDark;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.raycastTarget = false;
        }

        private void BuildCardTopPill(Transform parent)
        {
            var go = new GameObject("CardTopActionPill");
            go.transform.SetParent(parent, false);
            _cardTopPill = go.AddComponent<RectTransform>();
            _cardTopPill.anchorMin = Vector2.zero;
            _cardTopPill.anchorMax = Vector2.zero;
            _cardTopPill.pivot = new Vector2(0.5f, 0f);

            var bg = go.AddComponent<Image>();
            bg.sprite = VanillaArtFactory.GetVanillaPromptRibbonSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.42f);
            shadow.effectDistance = new Vector2(0f, -3f);

            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 8, 8);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = go.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _cardTopContent = _cardTopPill;
            go.SetActive(false);
        }

        private void BuildFocusFrame(Transform parent)
        {
            var go = new GameObject("FocusHighlightFrame");
            go.transform.SetParent(parent, false);
            _focusFrame = go.AddComponent<RectTransform>();
            _focusFrame.anchorMin = Vector2.zero;
            _focusFrame.anchorMax = Vector2.zero;
            _focusFrame.pivot = new Vector2(0.5f, 0.5f);

            _focusFrameImage = go.AddComponent<Image>();
            _focusFrameImage.sprite = XboxIconFactory.GetFocusFrameSprite();
            _focusFrameImage.type = Image.Type.Sliced;
            _focusFrameImage.raycastTarget = false;

            // Floating badge attached cleanly to top-right corner of focus frame (never blocks bottom text!)
            var badgeGo = new GameObject("FocusBadge");
            badgeGo.transform.SetParent(go.transform, false);
            _focusBadge = badgeGo.AddComponent<RectTransform>();
            _focusBadge.anchorMin = new Vector2(1f, 1f);
            _focusBadge.anchorMax = new Vector2(1f, 1f);
            _focusBadge.pivot = new Vector2(0.5f, 0.5f);
            _focusBadge.anchoredPosition = new Vector2(-4f, -4f);
            _focusBadge.sizeDelta = new Vector2(32f, 32f);

            _focusBadgeIcon = badgeGo.AddComponent<Image>();
            _focusBadgeIcon.sprite = XboxIconFactory.GetIcon(XboxIcon.A);
            _focusBadgeIcon.preserveAspect = true;
            _focusBadgeIcon.raycastTarget = false;

            go.SetActive(false);
        }

        private void BuildInlineBadges(Transform parent)
        {
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject($"InlineBadge_{i}");
                go.transform.SetParent(parent, false);
                var rect = go.AddComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(38f, 28f);

                var img = go.AddComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                go.SetActive(false);

                _inlineBadges.Add(new InlineBadgeSlot { Root = go, Rect = rect, Icon = img });
            }
        }

        private void BuildRadialHoldRing(Transform parent)
        {
            _holdRingRoot = new GameObject("RadialHoldChargeWidget");
            _holdRingRoot.transform.SetParent(parent, false);
            _holdRingRect = _holdRingRoot.AddComponent<RectTransform>();
            _holdRingRect.anchorMin = new Vector2(0.5f, 0.5f);
            _holdRingRect.anchorMax = new Vector2(0.5f, 0.5f);
            _holdRingRect.pivot = new Vector2(0.5f, 0.5f);
            _holdRingRect.anchoredPosition = new Vector2(0f, 150f);
            _holdRingRect.sizeDelta = new Vector2(260f, 150f);

            // Dark circular backdrop
            var circleGo = new GameObject("CircleBg");
            circleGo.transform.SetParent(_holdRingRoot.transform, false);
            var cRt = circleGo.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0.5f, 1f);
            cRt.anchorMax = new Vector2(0.5f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.anchoredPosition = Vector2.zero;
            cRt.sizeDelta = new Vector2(102f, 102f);

            var bgImg = circleGo.AddComponent<Image>();
            bgImg.sprite = XboxIconFactory.GetCircleBackdropSprite();
            bgImg.raycastTarget = false;

            // Unfilled subtle ring track
            var trackGo = new GameObject("RingTrack");
            trackGo.transform.SetParent(circleGo.transform, false);
            var trRt = trackGo.AddComponent<RectTransform>();
            trRt.anchorMin = Vector2.zero;
            trRt.anchorMax = Vector2.one;
            trRt.offsetMin = Vector2.zero;
            trRt.offsetMax = Vector2.zero;
            var trImg = trackGo.AddComponent<Image>();
            trImg.sprite = XboxIconFactory.GetRadialRingSprite();
            trImg.color = new Color(1f, 1f, 1f, 0.16f);
            trImg.raycastTarget = false;

            // Animated 360° golden-orange fill ring
            var fillGo = new GameObject("RingFill");
            fillGo.transform.SetParent(circleGo.transform, false);
            var fRt = fillGo.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            _holdRingFill = fillGo.AddComponent<Image>();
            _holdRingFill.sprite = XboxIconFactory.GetRadialRingSprite();
            _holdRingFill.type = Image.Type.Filled;
            _holdRingFill.fillMethod = Image.FillMethod.Radial360;
            _holdRingFill.fillOrigin = (int)Image.Origin360.Top;
            _holdRingFill.fillClockwise = true;
            _holdRingFill.color = new Color(1f, 0.78f, 0.18f, 1f);
            _holdRingFill.raycastTarget = false;

            // Center Xbox button icon
            var iconGo = new GameObject("CenterIcon");
            iconGo.transform.SetParent(circleGo.transform, false);
            var iRt = iconGo.AddComponent<RectTransform>();
            iRt.anchorMin = new Vector2(0.5f, 0.5f);
            iRt.anchorMax = new Vector2(0.5f, 0.5f);
            iRt.pivot = new Vector2(0.5f, 0.5f);
            iRt.sizeDelta = new Vector2(54f, 38f);
            _holdRingCenterIcon = iconGo.AddComponent<Image>();
            _holdRingCenterIcon.preserveAspect = true;
            _holdRingCenterIcon.raycastTarget = false;

            // Label pill below the ring
            var lblBgGo = new GameObject("LabelPill");
            lblBgGo.transform.SetParent(_holdRingRoot.transform, false);
            var lRt = lblBgGo.AddComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0.5f, 0f);
            lRt.anchorMax = new Vector2(0.5f, 0f);
            lRt.pivot = new Vector2(0.5f, 0f);
            lRt.anchoredPosition = new Vector2(0f, 4f);
            lRt.sizeDelta = new Vector2(250f, 38f);
            var lBg = lblBgGo.AddComponent<Image>();
            lBg.sprite = XboxIconFactory.GetPillBgSprite();
            lBg.type = Image.Type.Sliced;
            lBg.raycastTarget = false;

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(lblBgGo.transform, false);
            var tRt = txtGo.AddComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(10f, 0f);
            tRt.offsetMax = new Vector2(-10f, 0f);
            _holdRingLabel = txtGo.AddComponent<Text>();
            _holdRingLabel.font = ChineseFontHelper.GetUnityFont();
            _holdRingLabel.fontSize = 19;
            _holdRingLabel.fontStyle = FontStyle.Bold;
            _holdRingLabel.alignment = TextAnchor.MiddleCenter;
            _holdRingLabel.color = new Color(1f, 0.95f, 0.80f, 1f);
            _holdRingLabel.raycastTarget = false;

            _holdRingRoot.SetActive(false);
        }

        private void BuildToast(Transform parent)
        {
            _toastObj = new GameObject("ToastNotification");
            _toastObj.transform.SetParent(parent, false);
            var rect = _toastObj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -20f);
            rect.sizeDelta = new Vector2(440f, 52f);

            var bg = _toastObj.AddComponent<Image>();
            bg.sprite = XboxIconFactory.GetPillBgSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var textGo = new GameObject("ToastText");
            textGo.transform.SetParent(_toastObj.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 4f);
            textRect.offsetMax = new Vector2(-18f, -4f);

            _toastText = textGo.AddComponent<Text>();
            _toastText.font = ChineseFontHelper.GetUnityFont();
            _toastText.fontSize = 21;
            _toastText.fontStyle = FontStyle.Bold;
            _toastText.alignment = TextAnchor.MiddleCenter;
            _toastText.color = new Color(1f, 0.96f, 0.85f, 1f);
            _toastText.raycastTarget = false;

            _toastObj.SetActive(false);
        }

        private void BuildCursorReticle(Transform parent)
        {
            var go = new GameObject("VirtualCursorReticle");
            go.transform.SetParent(parent, false);
            _cursorReticle = go.AddComponent<RectTransform>();
            _cursorReticle.anchorMin = Vector2.zero;
            _cursorReticle.anchorMax = Vector2.zero;
            _cursorReticle.pivot = new Vector2(0.5f, 0.5f);
            _cursorReticle.sizeDelta = new Vector2(36f, 36f);

            var img = go.AddComponent<Image>();
            img.sprite = XboxIconFactory.GetCursorSprite();
            img.raycastTarget = false;
            go.SetActive(false);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // LB Function Layer smooth fade
            float lbTarget = (_promptsVisible && _lbOverlayOpen && ModConfig.ShowButtonPrompts.Value) ? 1f : 0f;
            if (Mathf.Abs(_lbOverlayGroup.alpha - lbTarget) > 0.001f)
            {
                _lbOverlayGroup.alpha = Mathf.MoveTowards(_lbOverlayGroup.alpha, lbTarget, dt * 10f);
            }

            // Contextual Mode Hint Banner fade & smooth position follow
            float modeHintTarget = (_promptsVisible && _modeHintOpen && !_lbOverlayOpen && ModConfig.ShowButtonPrompts.Value) ? 1f : 0f;
            if (Mathf.Abs(_modeHintGroup.alpha - modeHintTarget) > 0.001f)
            {
                _modeHintGroup.alpha = Mathf.MoveTowards(_modeHintGroup.alpha, modeHintTarget, dt * 10f);
            }
            if (_modeHintOpen && _modeHintHasPos)
            {
                _modeHintContainer.anchoredPosition = Vector2.Lerp(_modeHintContainer.anchoredPosition, _modeHintTargetPos, Mathf.Clamp01(dt * 18f));
            }

            // Tiny top-right [LB] corner hint fade (visible in gamepad mode when LB overlay is closed)
            float cornerTarget = (_promptsVisible && !_lbOverlayOpen && ModConfig.ShowButtonPrompts.Value) ? 0.85f : 0f;
            if (Mathf.Abs(_cornerHintGroup.alpha - cornerTarget) > 0.001f)
            {
                _cornerHintGroup.alpha = Mathf.MoveTowards(_cornerHintGroup.alpha, cornerTarget, dt * 6f);
            }

            // Smooth card-top action pill tracking
            if (_cardTopActive && _cardTopPill.gameObject.activeSelf)
            {
                _cardTopPill.anchoredPosition = Vector2.Lerp(_cardTopPill.anchoredPosition, _cardTopTargetPos, Mathf.Clamp01(dt * 24f));
            }

            // Smooth focus frame interpolation & pulse
            if (_focusActive && _focusFrame.gameObject.activeSelf)
            {
                _focusFrame.anchoredPosition = Vector2.Lerp(_focusFrame.anchoredPosition, _focusTargetPos, Mathf.Clamp01(dt * 24f));
                _focusFrame.sizeDelta = Vector2.Lerp(_focusFrame.sizeDelta, _focusTargetSize, Mathf.Clamp01(dt * 24f));
                float pulse = 0.82f + Mathf.Sin(Time.unscaledTime * 6.5f) * 0.18f;
                _focusFrameImage.color = new Color(1f, 0.90f, 0.35f, pulse);
            }

            // Toast expiry
            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f)
                {
                    _toastObj.SetActive(false);
                }
            }
        }

        public void SetPromptsVisible(bool visible)
        {
            _promptsVisible = visible;
            if (!visible)
            {
                _lbOverlayOpen = false;
                _modeHintOpen = false;
                HideFocusFrame();
                HideCardTopPrompts();
                HideRadialHold();
                ResetInlineBadges();
                SetVirtualCursorVisible(false, Vector2.zero);
            }
        }

        /// <summary>
        /// Kept as a compatibility no-op for the removed bottom bar:
        /// we no longer show a permanent bottom bar that blocks hand cards!
        /// </summary>
        public void SetPrompts(params PromptEntry[] entries)
        {
            // Intentionally do not render a bottom bar (cards live at the bottom of the screen).
        }

        public void ShowLBFunctionOverlay(params PromptEntry[] entries)
        {
            _lbOverlayOpen = entries != null && entries.Length > 0;
            if (!_lbOverlayOpen) return;

            if (!AreSamePrompts(_lastLBPrompts, entries))
            {
                _lastLBPrompts = (PromptEntry[])entries.Clone();
                RebuildPromptRow(_lbOverlayContainer, _lbItems, entries, 19, 26f);
            }
        }

        public void HideLBFunctionOverlay()
        {
            _lbOverlayOpen = false;
        }

        public void ShowModeHintBanner(params PromptEntry[] entries)
        {
            ShowModeHintBannerAtCanvasPos(new Vector2(_canvasRect.rect.width * 0.5f, 160f), entries);
        }

        public void ShowModeHintBannerAboveWorld(Vector3 worldTopPos, float verticalCanvasOffset, params PromptEntry[] entries)
        {
            Camera c = Camera.main;
            if (c == null)
            {
                ShowModeHintBanner(entries);
                return;
            }
            Vector3 sp = c.WorldToScreenPoint(worldTopPos);
            if (sp.z < 0f)
            {
                ShowModeHintBanner(entries);
                return;
            }
            Vector2 canvasPos = ScreenToCanvasPoint(new Vector2(sp.x, sp.y)) + new Vector2(0f, verticalCanvasOffset);
            ShowModeHintBannerAtCanvasPos(canvasPos, entries);
        }

        private void ShowModeHintBannerAtCanvasPos(Vector2 canvasPos, PromptEntry[] entries)
        {
            bool wasOpen = _modeHintOpen;
            _modeHintOpen = entries != null && entries.Length > 0;
            if (!_modeHintOpen) return;

            if (!AreSamePrompts(_lastModeHintPrompts, entries))
            {
                _lastModeHintPrompts = (PromptEntry[])entries.Clone();
                RebuildPromptRow(_modeHintContainer, _modeHintItems, entries, 19, 25f);
            }

            float halfW = Mathf.Max(180f, _modeHintContainer.rect.width * 0.5f + 16f);
            canvasPos.x = Mathf.Clamp(canvasPos.x, halfW, _canvasRect.rect.width - halfW);
            canvasPos.y = Mathf.Clamp(canvasPos.y, 60f, _canvasRect.rect.height - 90f);

            _modeHintTargetPos = canvasPos;
            if (!wasOpen || !_modeHintHasPos)
            {
                _modeHintContainer.anchoredPosition = canvasPos;
            }
            _modeHintHasPos = true;
        }

        public void HideModeHintBanner()
        {
            _modeHintOpen = false;
            _modeHintHasPos = false;
        }

        /// <summary>
        /// Displays a compact floating action pill directly ABOVE the focused card (e.g. [A] 出牌  [X] 转法力).
        /// </summary>
        public void ShowCardTopPrompts(Vector3 cardWorldPos, float verticalCanvasOffset, params PromptEntry[] entries)
        {
            if (!_promptsVisible || !ModConfig.ShowButtonPrompts.Value || entries == null || entries.Length == 0)
            {
                HideCardTopPrompts();
                return;
            }

            Camera c = Camera.main;
            if (c == null)
            {
                HideCardTopPrompts();
                return;
            }

            Vector3 sp = c.WorldToScreenPoint(cardWorldPos);
            if (sp.z < 0f)
            {
                HideCardTopPrompts();
                return;
            }

            if (!AreSamePrompts(_lastCardTopPrompts, entries))
            {
                _lastCardTopPrompts = (PromptEntry[])entries.Clone();
                RebuildPromptRow(_cardTopContent, _cardTopItems, entries, 18, 24f);
            }

            Vector2 canvasPos = ScreenToCanvasPoint(new Vector2(sp.x, sp.y)) + new Vector2(0f, verticalCanvasOffset);
            canvasPos.x = Mathf.Clamp(canvasPos.x, 140f, _canvasRect.rect.width - 140f);
            canvasPos.y = Mathf.Clamp(canvasPos.y, 60f, _canvasRect.rect.height - 70f);

            bool wasHidden = !_cardTopActive || !_cardTopPill.gameObject.activeSelf;
            _cardTopActive = true;
            _cardTopTargetPos = canvasPos;
            if (wasHidden)
            {
                _cardTopPill.anchoredPosition = canvasPos;
                _cardTopPill.gameObject.SetActive(true);
            }
        }

        public void HideCardTopPrompts()
        {
            _cardTopActive = false;
            if (_cardTopPill != null && _cardTopPill.gameObject.activeSelf)
            {
                _cardTopPill.gameObject.SetActive(false);
            }
        }

        public void ShowRadialHold(XboxIcon icon, string label, float progress01)
        {
            if (_holdRingRoot == null) return;
            _holdRingActive = true;
            if (!_holdRingRoot.activeSelf) _holdRingRoot.SetActive(true);

            float p = Mathf.Clamp01(progress01);
            _holdRingFill.fillAmount = p;
            _holdRingCenterIcon.sprite = XboxIconFactory.GetIcon(icon);
            _holdRingLabel.text = label;

            // Subtle elastic scale-up as charge builds to 100%
            float s = 0.94f + p * 0.14f;
            _holdRingRect.localScale = new Vector3(s, s, 1f);
            _holdRingFill.color = Color.Lerp(new Color(1f, 0.76f, 0.20f, 1f), new Color(1f, 0.42f, 0.12f, 1f), p);
        }

        public void HideRadialHold()
        {
            if (!_holdRingActive) return;
            _holdRingActive = false;
            if (_holdRingRoot != null && _holdRingRoot.activeSelf)
            {
                _holdRingRoot.SetActive(false);
            }
        }

        private static bool AreSamePrompts(PromptEntry[] prev, PromptEntry[] next)
        {
            if (prev == null || next == null || prev.Length != next.Length) return false;
            for (int i = 0; i < next.Length; i++)
            {
                if (prev[i].Icon != next[i].Icon || !string.Equals(prev[i].Label, next[i].Label, System.StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static void RebuildPromptRow(RectTransform container, List<GameObject> pool, PromptEntry[] entries, int fontSize, float iconSize)
        {
            foreach (var obj in pool)
            {
                if (obj != null) Destroy(obj);
            }
            pool.Clear();

            TMP_FontAsset tmpFont = ChineseFontHelper.GetTmpFont();
            Font unityFont = ChineseFontHelper.GetUnityFont();

            for (int i = 0; i < entries.Length; i++)
            {
                // Add subtle warm dot divider between items for crisp readability
                if (i > 0)
                {
                    var sepGo = new GameObject("Sep");
                    sepGo.transform.SetParent(container, false);
                    var sepLe = sepGo.AddComponent<LayoutElement>();
                    sepLe.preferredWidth = 8f;
                    sepLe.preferredHeight = iconSize;
                    if (tmpFont != null)
                    {
                        var st = sepGo.AddComponent<TextMeshProUGUI>();
                        st.font = tmpFont;
                        st.fontSize = fontSize;
                        st.text = "·";
                        st.color = new Color(0.68f, 0.52f, 0.36f, 0.85f);
                        st.alignment = TextAlignmentOptions.Center;
                        st.raycastTarget = false;
                    }
                    else
                    {
                        var st = sepGo.AddComponent<Text>();
                        st.font = unityFont;
                        st.fontSize = fontSize;
                        st.text = "·";
                        st.color = new Color(0.68f, 0.52f, 0.36f, 0.85f);
                        st.alignment = TextAnchor.MiddleCenter;
                        st.raycastTarget = false;
                    }
                    pool.Add(sepGo);
                }

                var entry = entries[i];
                var item = new GameObject("PromptItem");
                item.transform.SetParent(container, false);

                var h = item.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 6f;
                h.childAlignment = TextAnchor.MiddleCenter;
                h.childControlWidth = true;
                h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;

                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(item.transform, false);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.sprite = XboxIconFactory.GetIcon(entry.Icon);
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                bool isWide = entry.Icon == XboxIcon.LB || entry.Icon == XboxIcon.RB || entry.Icon == XboxIcon.LT || entry.Icon == XboxIcon.RT;
                var iconLe = iconGo.AddComponent<LayoutElement>();
                iconLe.preferredWidth = isWide ? iconSize * 1.48f : iconSize;
                iconLe.preferredHeight = iconSize;

                var textGo = new GameObject("Label");
                textGo.transform.SetParent(item.transform, false);
                if (tmpFont != null)
                {
                    var tmp = textGo.AddComponent<TextMeshProUGUI>();
                    tmp.font = tmpFont;
                    tmp.fontSize = fontSize;
                    tmp.text = entry.Label;
                    tmp.color = VanillaArtFactory.InkDark;
                    tmp.alignment = TextAlignmentOptions.MidlineLeft;
                    tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    tmp.raycastTarget = false;
                }
                else
                {
                    var txt = textGo.AddComponent<Text>();
                    txt.font = unityFont;
                    txt.fontSize = fontSize;
                    txt.fontStyle = FontStyle.Bold;
                    txt.text = entry.Label;
                    txt.color = VanillaArtFactory.InkDark;
                    txt.alignment = TextAnchor.MiddleLeft;
                    txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    txt.raycastTarget = false;
                }

                pool.Add(item);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(container);
        }

        public void ShowFocusAtScreenRect(Vector2 screenCenter, Vector2 screenSize, XboxIcon? badge = XboxIcon.A)
        {
            if (!_promptsVisible || !ModConfig.ShowButtonPrompts.Value)
            {
                HideFocusFrame();
                return;
            }

            Vector2 canvasPos = ScreenToCanvasPoint(screenCenter);
            Vector2 scaleFactor = GetScreenToCanvasScale();
            Vector2 canvasSize = new Vector2(
                Mathf.Clamp(screenSize.x * scaleFactor.x, 44f, 600f),
                Mathf.Clamp(screenSize.y * scaleFactor.y, 44f, 520f));

            bool wasHidden = !_focusActive || !_focusFrame.gameObject.activeSelf;
            _focusActive = true;
            _focusTargetPos = canvasPos;
            _focusTargetSize = canvasSize;

            if (wasHidden)
            {
                _focusFrame.anchoredPosition = canvasPos;
                _focusFrame.sizeDelta = canvasSize;
                _focusFrame.gameObject.SetActive(true);
            }

            if (badge.HasValue)
            {
                _focusBadgeIcon.sprite = XboxIconFactory.GetIcon(badge.Value);
                _focusBadge.gameObject.SetActive(true);
            }
            else
            {
                _focusBadge.gameObject.SetActive(false);
            }
        }

        public void ShowFocusAtScreenPosCanvasSize(Vector2 screenCenter, Vector2 canvasSize, XboxIcon? badge = XboxIcon.A)
        {
            Vector2 scale = GetScreenToCanvasScale();
            ShowFocusAtScreenRect(screenCenter, new Vector2(canvasSize.x / scale.x, canvasSize.y / scale.y), badge);
        }

        public void ShowFocusAtWorldPoint(Vector3 worldPos, Vector2 canvasSize, XboxIcon? badge = XboxIcon.A, Camera cam = null)
        {
            Camera c = cam != null ? cam : Camera.main;
            if (c == null)
            {
                HideFocusFrame();
                return;
            }

            Vector3 sp = c.WorldToScreenPoint(worldPos);
            if (sp.z < 0f)
            {
                HideFocusFrame();
                return;
            }

            Vector2 scale = GetScreenToCanvasScale();
            ShowFocusAtScreenRect(new Vector2(sp.x, sp.y), new Vector2(canvasSize.x / scale.x, canvasSize.y / scale.y), badge);
        }

        public void HideFocusFrame()
        {
            _focusActive = false;
            if (_focusFrame != null && _focusFrame.gameObject.activeSelf)
            {
                _focusFrame.gameObject.SetActive(false);
            }
        }

        public void BeginInlineBadges()
        {
            _usedInlineBadges = 0;
        }

        public void PlaceInlineBadgeWorld(Vector3 worldPos, XboxIcon icon, Vector2 canvasOffset, Camera cam = null)
        {
            if (!_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            if (_usedInlineBadges >= _inlineBadges.Count) return;

            Camera c = cam != null ? cam : Camera.main;
            if (c == null) return;

            Vector3 sp = c.WorldToScreenPoint(worldPos);
            if (sp.z < 0f) return;

            PlaceInlineBadgeScreen(new Vector2(sp.x, sp.y), icon, canvasOffset);
        }

        public void PlaceInlineBadgeScreen(Vector2 screenPos, XboxIcon icon, Vector2 canvasOffset)
        {
            if (!_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            if (_usedInlineBadges >= _inlineBadges.Count) return;

            var slot = _inlineBadges[_usedInlineBadges++];
            bool isWide = icon == XboxIcon.LB || icon == XboxIcon.RB || icon == XboxIcon.LT || icon == XboxIcon.RT;
            slot.Rect.sizeDelta = isWide ? new Vector2(44f, 28f) : new Vector2(30f, 30f);
            slot.Rect.anchoredPosition = ScreenToCanvasPoint(screenPos) + canvasOffset;
            slot.Icon.sprite = XboxIconFactory.GetIcon(icon);
            if (!slot.Root.activeSelf) slot.Root.SetActive(true);
        }

        public void EndInlineBadges()
        {
            for (int i = _usedInlineBadges; i < _inlineBadges.Count; i++)
            {
                if (_inlineBadges[i].Root.activeSelf)
                {
                    _inlineBadges[i].Root.SetActive(false);
                }
            }
        }

        public void ResetInlineBadges()
        {
            _usedInlineBadges = 0;
            EndInlineBadges();
        }

        public void SetVirtualCursorVisible(bool visible, Vector2 unityScreenPos)
        {
            if (_cursorReticle == null) return;
            if (_cursorReticle.gameObject.activeSelf != visible)
            {
                _cursorReticle.gameObject.SetActive(visible);
            }
            if (visible)
            {
                _cursorReticle.anchoredPosition = ScreenToCanvasPoint(unityScreenPos);
            }
        }

        public void ShowToast(string message, float duration = 2.0f)
        {
            if (_toastObj == null) return;
            _toastText.text = message;
            _toastTimer = duration;
            _toastObj.SetActive(true);
        }

        public Vector2 ScreenToCanvasPoint(Vector2 screenPos)
        {
            if (_canvasRect == null || Screen.width <= 0 || Screen.height <= 0)
                return screenPos;

            return new Vector2(
                screenPos.x / Screen.width * _canvasRect.rect.width,
                screenPos.y / Screen.height * _canvasRect.rect.height);
        }

        private Vector2 GetScreenToCanvasScale()
        {
            if (_canvasRect == null || Screen.width <= 0 || Screen.height <= 0)
                return Vector2.one;

            return new Vector2(
                _canvasRect.rect.width / Screen.width,
                _canvasRect.rect.height / Screen.height);
        }
    }
}
