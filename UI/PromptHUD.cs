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

    public enum BadgeAnchor
    {
        Left,
        Right,
        Top,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        Center
    }

    /// <summary>
    /// Clutter-free Xbox HUD:
    /// - NO bottom bar obstructing hand cards or buttons!
    /// - Per-button inline Xbox badges placed cleanly OUTSIDE button edges via exact RectTransform/World bounds
    /// - Floating top-of-card action pill (e.g. [A] 打出  [X] 转法力 above the focused card)
    /// - On-demand LB Function Layer overlay (shown cleanly near top-center only while holding LB)
    /// - 360° Radial Hold-Charge Ring for every hold-to-trigger action (LB+RB, LB+LT, RT hold, B hold)
    /// - Golden focus highlight frame & inline world/UI badges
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
        private RectTransform _previewBadge;
        private Transform _previewHint;
        private int _previewFrame;

        public void MarkPreview(Transform hint)
        {
            _previewHint = hint;
            _previewFrame = Time.frameCount;
        }

        private void UpdatePreviewBadge()
        {
            bool show = _previewFrame == Time.frameCount && _previewHint != null &&
                _promptsVisible && ModConfig.ShowButtonPrompts.Value && Camera.main != null;
            if (!show)
            {
                if (_previewBadge != null) _previewBadge.gameObject.SetActive(false);
                return;
            }
            if (_previewBadge == null)
            {
                _previewBadge = Instantiate(_inlineBadges[0].Rect, _inlineBadges[0].Rect.parent);
                _previewBadge.GetComponent<Image>().sprite = XboxIconFactory.GetIcon(XboxIcon.RS);
                _previewBadge.sizeDelta = GetInlineBadgeSize(XboxIcon.RS);
            }
            var pos = Camera.main.WorldToScreenPoint(_previewHint.position);
            _previewBadge.gameObject.SetActive(pos.z > 0);
            _previewBadge.anchoredPosition = ClampBadgeToCanvas(ScreenToCanvasPoint(pos) + new Vector2(35f, 0f), _previewBadge.sizeDelta);
        }
        private readonly Vector3[] _badgeCornersScratch = new Vector3[4];

        // 6. 360° Radial Hold-Charge Ring
        private GameObject _holdRingRoot;
        private RectTransform _holdRingRect;
        private Image _holdRingFill;
        private Image _holdRingCenterIcon;
        private Text _holdRingLabel;
        private bool _holdRingActive;
        private Transform _holdTarget;
        private RectTransform _holdCaption;
        private readonly Dictionary<XboxIcon, Transform> _cardIcons = new();
        private readonly Dictionary<XboxIcon, Transform> _hintIcons = new();
        private bool _holdOnIcon;
        private int _holdFrame;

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
            rect.anchoredPosition = new Vector2(0f, -152f);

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

            // Floating badge tightly hugging the bottom-right corner of focus frame (never collides with BottomLeft fixed shortcuts!)
            var badgeGo = new GameObject("FocusBadge");
            badgeGo.transform.SetParent(go.transform, false);
            _focusBadge = badgeGo.AddComponent<RectTransform>();
            _focusBadge.anchorMin = new Vector2(1f, 0f);
            _focusBadge.anchorMax = new Vector2(1f, 0f);
            _focusBadge.pivot = new Vector2(0.5f, 0.5f);
            _focusBadge.anchoredPosition = new Vector2(-6f, 6f);
            _focusBadge.sizeDelta = new Vector2(26f, 26f);

            _focusBadgeIcon = badgeGo.AddComponent<Image>();
            _focusBadgeIcon.sprite = XboxIconFactory.GetIcon(XboxIcon.A);
            _focusBadgeIcon.preserveAspect = true;
            _focusBadgeIcon.raycastTarget = false;

            go.SetActive(false);
        }

        private void BuildInlineBadges(Transform parent)
        {
            for (int i = 0; i < 16; i++)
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

                var shadow = go.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.05f, 0.03f, 0.01f, 0.55f);
                shadow.effectDistance = new Vector2(0f, -2f);

                go.SetActive(false);

                _inlineBadges.Add(new InlineBadgeSlot { Root = go, Rect = rect, Icon = img });
            }
        }

        private void BuildRadialHoldRing(Transform parent)
        {
            _holdRingRoot = new GameObject("RadialHoldChargeWidget");
            _holdRingRoot.transform.SetParent(parent, false);
            _holdRingRect = _holdRingRoot.AddComponent<RectTransform>();
            _holdRingRect.anchorMin = _holdRingRect.anchorMax = Vector2.zero;
            _holdRingRect.pivot = new Vector2(0.5f, 0.5f);
            _holdRingRect.sizeDelta = new Vector2(46f, 46f);

            // Dark circular backdrop
            var circleGo = new GameObject("CircleBg");
            circleGo.transform.SetParent(_holdRingRoot.transform, false);
            var cRt = circleGo.AddComponent<RectTransform>();
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = cRt.offsetMax = Vector2.zero;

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
            iRt.sizeDelta = new Vector2(33f, 24f);
            _holdRingCenterIcon = iconGo.AddComponent<Image>();
            _holdRingCenterIcon.preserveAspect = true;
            _holdRingCenterIcon.raycastTarget = false;

            // Label pill below the ring
            var lblBgGo = new GameObject("LabelPill");
            lblBgGo.transform.SetParent(_holdRingRoot.transform, false);
            var lRt = lblBgGo.AddComponent<RectTransform>();
            _holdCaption = lRt;
            lRt.anchorMin = lRt.anchorMax = lRt.pivot = new Vector2(0.5f, 0.5f);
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
            _holdRingLabel.fontSize = 16;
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

            // Corner [LB] hint intentionally disabled so it never obscures the top-right Map / HUD area.
            if (_cornerHintGroup != null && _cornerHintGroup.gameObject.activeSelf)
            {
                _cornerHintGroup.gameObject.SetActive(false);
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
                RebuildPromptRow(_modeHintContainer, _modeHintItems, entries, 19, 25f, _hintIcons);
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
                RebuildPromptRow(_cardTopContent, _cardTopItems, entries, 18, 24f, _cardIcons);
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

        public void ShowPromptHold(XboxIcon icon, string label, float progress, bool card)
        {
            Transform target = null;
            if (card ? _cardTopActive : _modeHintOpen)
                (card ? _cardIcons : _hintIcons).TryGetValue(icon, out target);
            ShowRadialHold(icon, label, progress, target, onIcon: true);
        }

        public void ShowRadialHold(XboxIcon icon, string label, float progress01, Transform target, bool onIcon = false)
        {
            if (_holdRingRoot == null || !_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            _holdFrame = Time.frameCount;
            _holdTarget = target;
            _holdOnIcon = onIcon;
            _holdRingActive = true;
            if (!_holdRingRoot.activeSelf) _holdRingRoot.SetActive(true);
            float p = Mathf.Clamp01(progress01);
            _holdRingFill.fillAmount = p;
            _holdRingCenterIcon.sprite = XboxIconFactory.GetIcon(icon);
            _holdRingLabel.text = label;
            _holdRingFill.color = Color.Lerp(new Color(1f, 0.76f, 0.20f, 1f), new Color(1f, 0.42f, 0.12f, 1f), p);
        }

        private void LateUpdate()
        {
            UpdatePreviewBadge();
            if (!_holdRingActive) return;
            if (_holdFrame != Time.frameCount)
            {
                HideRadialHold();
                return;
            }

            // Resolve after the card pill and banner have followed their moving targets.
            var canvas = _canvasRect.rect.size;
            Vector2 pos = new Vector2(canvas.x * 0.5f, _holdOnIcon ? 136f : canvas.y - 90f);
            bool anchored = false;
            if (_holdTarget != null && _holdTarget.gameObject.activeInHierarchy &&
                TryGetTransformCanvasBounds(_holdTarget, out var min, out var max) &&
                max.x > 0f && max.y > 0f && min.x < canvas.x && min.y < canvas.y)
            {
                anchored = true;
                pos = _holdOnIcon ? (min + max) * 0.5f : BottomLeftBadgeCenter(min, max);
            }

            bool compact = anchored && _holdOnIcon;
            float diameter = compact ? 36f : 46f;
            _holdRingRect.sizeDelta = Vector2.one * diameter;
            _holdRingCenterIcon.rectTransform.sizeDelta = compact ? new Vector2(27f, 21f) : new Vector2(33f, 24f);
            pos = ClampBadgeToCanvas(pos, _holdRingRect.sizeDelta);
            _holdRingRect.anchoredPosition = pos;
            _holdCaption.gameObject.SetActive(!compact);
            if (!compact)
            {
                float width = Mathf.Clamp(_holdRingLabel.preferredWidth + 26f, 86f, canvas.x - 16f);
                _holdCaption.sizeDelta = new Vector2(width, 30f);
                float x = Mathf.Clamp(pos.x, width * 0.5f + 8f, canvas.x - width * 0.5f - 8f);
                _holdCaption.anchoredPosition = new Vector2(x - pos.x, pos.y < 70f ? 41f : -41f);
            }
        }

        public void HideRadialHold()
        {
            if (!_holdRingActive) return;
            _holdRingActive = false;
            _holdTarget = null;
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

        private static void RebuildPromptRow(RectTransform container, List<GameObject> pool, PromptEntry[] entries, int fontSize, float iconSize,
            Dictionary<XboxIcon, Transform> icons = null)
        {
            icons?.Clear();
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
                if (icons != null) icons[entry.Icon] = iconGo.transform;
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

        public void ShowFocusAtWorldBounds(Bounds worldBounds, Vector3 fallbackPos, Vector2 fallbackCanvasSize, XboxIcon? badge = XboxIcon.A, Camera cam = null)
        {
            Camera c = cam != null ? cam : Camera.main;
            if (c != null && worldBounds.size.sqrMagnitude > 0.001f)
            {
                Vector3 bl = c.WorldToScreenPoint(new Vector3(worldBounds.min.x, worldBounds.min.y, worldBounds.center.z));
                Vector3 tr = c.WorldToScreenPoint(new Vector3(worldBounds.max.x, worldBounds.max.y, worldBounds.center.z));
                if (bl.z > 0f && tr.z > 0f)
                {
                    Vector2 center = new Vector2((bl.x + tr.x) * 0.5f, (bl.y + tr.y) * 0.5f);
                    Vector2 size = new Vector2(Mathf.Abs(tr.x - bl.x) + 10f, Mathf.Abs(tr.y - bl.y) + 10f);
                    ShowFocusAtScreenRect(center, size, badge);
                    return;
                }
            }
            ShowFocusAtWorldPoint(fallbackPos, fallbackCanvasSize, badge, c);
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

            Vector2 size = GetInlineBadgeSize(icon);
            Vector2 canvasPos = ClampBadgeToCanvas(ScreenToCanvasPoint(screenPos) + canvasOffset, size);
            AssignInlineBadgeSlot(canvasPos, size, icon);
        }

        /// <summary>
        /// Follow the visible text or sprite of the selected menu entry.
        /// </summary>
        public void PlaceMenuBadge(Transform target, TextMeshProUGUI text = null)
        {
            if (target == null || !_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            // Use rendered glyph bounds rather than the full width of the menu row.
            if (text != null && text.isActiveAndEnabled && text.textBounds.size.x > 0f)
            {
                var canvas = text.canvas;
                var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? canvas.worldCamera ?? Camera.main : null;
                var bounds = text.textBounds;
                var corner = text.transform.TransformPoint(new Vector3(bounds.max.x, bounds.min.y, 0f));
                var point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                PlaceInlineBadgeScreen(point, XboxIcon.A, new Vector2(15f, 4f));
                return;
            }
            PlaceInlineBadgeOnTransform(target, XboxIcon.A, BadgeAnchor.BottomRight, -4f);
        }

        public void PlaceInlineBadgeOnTransform(Transform target, XboxIcon icon, BadgeAnchor anchor = BadgeAnchor.BottomLeft, float margin = 0f)
        {
            if (target == null || !_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            if (_usedInlineBadges >= _inlineBadges.Count) return;

            if (TryGetTransformCanvasBounds(target, out Vector2 minCanvas, out Vector2 maxCanvas))
            {
                PlaceInlineBadgeOnCanvasRect(minCanvas, maxCanvas, icon, anchor, margin);
            }
        }

        /// <summary>
        /// Places an inline Xbox badge cleanly relative to a world-space Bounds (e.g., sprite/collider/card/relic).
        /// </summary>
        public void PlaceInlineBadgeOnWorldBounds(Bounds worldBounds, XboxIcon icon, BadgeAnchor anchor = BadgeAnchor.BottomLeft, float margin = 0f, Camera cam = null)
        {
            if (!_promptsVisible || !ModConfig.ShowButtonPrompts.Value) return;
            if (_usedInlineBadges >= _inlineBadges.Count) return;

            Camera c = cam != null ? cam : Camera.main;
            if (c == null) return;

            Vector3 bl = c.WorldToScreenPoint(new Vector3(worldBounds.min.x, worldBounds.min.y, worldBounds.center.z));
            Vector3 tr = c.WorldToScreenPoint(new Vector3(worldBounds.max.x, worldBounds.max.y, worldBounds.center.z));
            if (bl.z < 0f || tr.z < 0f) return;

            Vector2 c0 = ScreenToCanvasPoint(new Vector2(bl.x, bl.y));
            Vector2 c1 = ScreenToCanvasPoint(new Vector2(tr.x, tr.y));
            Vector2 minC = new Vector2(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y));
            Vector2 maxC = new Vector2(Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            PlaceInlineBadgeOnCanvasRect(minC, maxC, icon, anchor, margin);
        }

        private static Vector2 BottomLeftBadgeCenter(Vector2 min, Vector2 max)
        {
            return min + new Vector2(Mathf.Clamp((max.x - min.x) * 0.08f, 6f, 14f),
                Mathf.Clamp((max.y - min.y) * 0.14f, 6f, 12f));
        }

        private void PlaceInlineBadgeOnCanvasRect(Vector2 minCanvas, Vector2 maxCanvas, XboxIcon icon, BadgeAnchor anchor, float margin)
        {
            Vector2 size = GetInlineBadgeSize(icon);
            float halfW = size.x * 0.5f;
            float halfH = size.y * 0.5f;
            float rectW = Mathf.Max(1f, maxCanvas.x - minCanvas.x);
            float rectH = Mathf.Max(1f, maxCanvas.y - minCanvas.y);
            float cx = (minCanvas.x + maxCanvas.x) * 0.5f;
            float cy = (minCanvas.y + maxCanvas.y) * 0.5f;

            // Corner-hugging inset: slightly overlaps the corner rim ("压一个角") so badges never float far away
            float insetX = Mathf.Clamp(rectW * 0.08f, 6f, 14f);
            float insetY = Mathf.Clamp(rectH * 0.14f, 6f, 12f);

            Vector2 pos;
            switch (anchor)
            {
                case BadgeAnchor.Left:
                    pos = new Vector2(minCanvas.x - halfW - margin, cy);
                    break;
                case BadgeAnchor.Right:
                    pos = new Vector2(maxCanvas.x + halfW + margin, cy);
                    break;
                case BadgeAnchor.Top:
                    pos = new Vector2(cx, maxCanvas.y + halfH + margin);
                    break;
                case BadgeAnchor.Bottom:
                    pos = new Vector2(cx, minCanvas.y - halfH - margin);
                    break;
                case BadgeAnchor.TopLeft:
                    pos = new Vector2(minCanvas.x + insetX - margin, maxCanvas.y - insetY + margin);
                    break;
                case BadgeAnchor.TopRight:
                    pos = new Vector2(maxCanvas.x - insetX + margin, maxCanvas.y - insetY + margin);
                    break;
                case BadgeAnchor.BottomLeft:
                    pos = BottomLeftBadgeCenter(minCanvas, maxCanvas) - Vector2.one * margin;
                    break;
                case BadgeAnchor.BottomRight:
                    pos = new Vector2(maxCanvas.x - insetX + margin, minCanvas.y + insetY - margin);
                    break;
                default:
                    pos = new Vector2(cx, cy);
                    break;
            }

            AssignInlineBadgeSlot(ClampBadgeToCanvas(pos, size), size, icon);
        }

        private bool TryGetTransformCanvasBounds(Transform target, out Vector2 minCanvas, out Vector2 maxCanvas)
        {
            minCanvas = Vector2.zero;
            maxCanvas = Vector2.zero;
            if (target == null) return false;

            // Prefer the Button's actual visible targetGraphic RectTransform when available to avoid oversized invisible wrapper rects
            RectTransform rt = target as RectTransform;
            var btn = target.GetComponent<Button>();
            if (btn != null && btn.targetGraphic != null && btn.targetGraphic.gameObject.activeInHierarchy && btn.targetGraphic.rectTransform != null)
            {
                rt = btn.targetGraphic.rectTransform;
            }

            if (rt != null)
            {
                rt.GetWorldCorners(_badgeCornersScratch);
                Canvas canvas = rt.GetComponentInParent<Canvas>();
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    ? (canvas.worldCamera != null ? canvas.worldCamera : Camera.main)
                    : null;

                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 sp = cam != null ? cam.WorldToScreenPoint(_badgeCornersScratch[i]) : _badgeCornersScratch[i];
                    if (cam != null && sp.z < 0f) return false;
                    Vector2 cp = ScreenToCanvasPoint(new Vector2(sp.x, sp.y));
                    if (cp.x < minX) minX = cp.x;
                    if (cp.x > maxX) maxX = cp.x;
                    if (cp.y < minY) minY = cp.y;
                    if (cp.y > maxY) maxY = cp.y;
                }

                // Guard against degenerate zero-size container RectTransforms
                if (maxX - minX < 8f && maxY - minY < 8f)
                {
                    float cx = (minX + maxX) * 0.5f;
                    float cy = (minY + maxY) * 0.5f;
                    minCanvas = new Vector2(cx - 24f, cy - 20f);
                    maxCanvas = new Vector2(cx + 24f, cy + 20f);
                }
                else
                {
                    minCanvas = new Vector2(minX, minY);
                    maxCanvas = new Vector2(maxX, maxY);
                }
                return true;
            }

            // World-space: prefer SpriteRenderer tight visual bounds over potentially oversized Collider2D
            Camera mainCam = Camera.main;
            if (mainCam == null) return false;

            Bounds wb;
            var sr = target.GetComponentInChildren<SpriteRenderer>();
            var col = target.GetComponent<Collider2D>();
            if (sr != null && sr.bounds.size.sqrMagnitude > 0.001f)
                wb = sr.bounds;
            else if (col != null && col.bounds.size.sqrMagnitude > 0.001f)
                wb = col.bounds;
            else
                wb = new Bounds(target.position, new Vector3(0.9f, 0.9f, 0f));

            Vector3 bl = mainCam.WorldToScreenPoint(new Vector3(wb.min.x, wb.min.y, wb.center.z));
            Vector3 tr = mainCam.WorldToScreenPoint(new Vector3(wb.max.x, wb.max.y, wb.center.z));
            if (bl.z < 0f || tr.z < 0f) return false;

            Vector2 c0 = ScreenToCanvasPoint(new Vector2(bl.x, bl.y));
            Vector2 c1 = ScreenToCanvasPoint(new Vector2(tr.x, tr.y));
            minCanvas = new Vector2(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y));
            maxCanvas = new Vector2(Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            return true;
        }

        private static Vector2 GetInlineBadgeSize(XboxIcon icon)
        {
            bool isWide = icon == XboxIcon.LB || icon == XboxIcon.RB || icon == XboxIcon.LT || icon == XboxIcon.RT;
            return isWide ? new Vector2(36f, 23f) : new Vector2(26f, 26f);
        }

        private Vector2 ClampBadgeToCanvas(Vector2 pos, Vector2 size)
        {
            if (_canvasRect == null) return pos;
            float padX = size.x * 0.5f + 8f;
            float padY = size.y * 0.5f + 8f;
            return new Vector2(
                Mathf.Clamp(pos.x, padX, _canvasRect.rect.width - padX),
                Mathf.Clamp(pos.y, padY, _canvasRect.rect.height - padY));
        }

        private void AssignInlineBadgeSlot(Vector2 canvasPos, Vector2 size, XboxIcon icon)
        {
            if (_usedInlineBadges >= _inlineBadges.Count) return;
            var slot = _inlineBadges[_usedInlineBadges++];
            slot.Rect.sizeDelta = size;
            slot.Rect.anchoredPosition = canvasPos;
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
