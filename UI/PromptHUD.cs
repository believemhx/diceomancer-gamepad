using System.Collections.Generic;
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
    /// Renders Xbox button prompt bar, floating focus highlight frame,
    /// inline world/UI badges, virtual cursor reticle, and Quick SL toast/progress bar.
    /// </summary>
    public class PromptHUD : MonoBehaviour
    {
        public static PromptHUD Instance { get; private set; }

        private Canvas _canvas;
        private RectTransform _canvasRect;

        // Bottom prompt bar
        private CanvasGroup _barGroup;
        private RectTransform _barContainer;
        private readonly List<GameObject> _barItems = new List<GameObject>();
        private PromptEntry[] _lastPrompts = System.Array.Empty<PromptEntry>();
        private bool _promptsVisible;

        // Focus highlight frame
        private RectTransform _focusFrame;
        private Image _focusFrameImage;
        private RectTransform _focusBadge;
        private Image _focusBadgeIcon;
        private bool _focusActive;
        private Vector2 _focusTargetPos;
        private Vector2 _focusTargetSize;

        // Inline badges (up to 6 simultaneous badges for EndTurn / Dice / Piles / etc.)
        private readonly List<InlineBadgeSlot> _inlineBadges = new List<InlineBadgeSlot>();
        private int _usedInlineBadges;

        // Virtual cursor reticle
        private RectTransform _cursorReticle;

        // Toast & progress bar
        private GameObject _toastObj;
        private Text _toastText;
        private Image _toastProgressFill;
        private GameObject _toastProgressBg;
        private float _toastTimer;
        private bool _isProgressToastActive;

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

            BuildBottomBar(go.transform);
            BuildFocusFrame(go.transform);
            BuildInlineBadges(go.transform);
            BuildToast(go.transform);
            BuildCursorReticle(go.transform);
        }

        private void BuildBottomBar(Transform parent)
        {
            var barGo = new GameObject("BottomPromptBar");
            barGo.transform.SetParent(parent, false);
            var rect = barGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 14f);

            var bg = barGo.AddComponent<Image>();
            bg.sprite = XboxIconFactory.GetPillBgSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            _barGroup = barGo.AddComponent<CanvasGroup>();
            _barGroup.blocksRaycasts = false;
            _barGroup.interactable = false;
            _barGroup.alpha = 0f;

            var layout = barGo.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 8, 8);
            layout.spacing = 22f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = barGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _barContainer = rect;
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

            // Floating badge attached to bottom-right of focus frame
            var badgeGo = new GameObject("FocusBadge");
            badgeGo.transform.SetParent(go.transform, false);
            _focusBadge = badgeGo.AddComponent<RectTransform>();
            _focusBadge.anchorMin = new Vector2(1f, 0f);
            _focusBadge.anchorMax = new Vector2(1f, 0f);
            _focusBadge.pivot = new Vector2(0.5f, 0.5f);
            _focusBadge.anchoredPosition = new Vector2(-4f, 4f);
            _focusBadge.sizeDelta = new Vector2(34f, 34f);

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

                _inlineBadges.Add(new InlineBadgeSlot
                {
                    Root = go,
                    Rect = rect,
                    Icon = img
                });
            }
        }

        private void BuildToast(Transform parent)
        {
            _toastObj = new GameObject("ToastNotification");
            _toastObj.transform.SetParent(parent, false);
            var rect = _toastObj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -24f);
            rect.sizeDelta = new Vector2(420f, 68f);

            var bg = _toastObj.AddComponent<Image>();
            bg.sprite = XboxIconFactory.GetPillBgSprite();
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var textGo = new GameObject("ToastText");
            textGo.transform.SetParent(_toastObj.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = new Vector2(0f, 0.28f);
            textRect.anchorMax = new Vector2(1f, 0.92f);
            textRect.offsetMin = new Vector2(18f, 0f);
            textRect.offsetMax = new Vector2(-18f, 0f);

            _toastText = textGo.AddComponent<Text>();
            _toastText.font = ChineseFontHelper.GetUnityFont();
            _toastText.fontSize = 22;
            _toastText.fontStyle = FontStyle.Bold;
            _toastText.alignment = TextAnchor.MiddleCenter;
            _toastText.color = new Color(1f, 0.96f, 0.85f, 1f);
            _toastText.raycastTarget = false;

            _toastProgressBg = new GameObject("ProgressBg");
            _toastProgressBg.transform.SetParent(_toastObj.transform, false);
            var pBgRect = _toastProgressBg.AddComponent<RectTransform>();
            pBgRect.anchorMin = new Vector2(0.08f, 0.14f);
            pBgRect.anchorMax = new Vector2(0.92f, 0.26f);
            pBgRect.offsetMin = Vector2.zero;
            pBgRect.offsetMax = Vector2.zero;
            var pBgImg = _toastProgressBg.AddComponent<Image>();
            pBgImg.color = new Color(1f, 1f, 1f, 0.18f);
            pBgImg.raycastTarget = false;

            var fillGo = new GameObject("ProgressFill");
            fillGo.transform.SetParent(_toastProgressBg.transform, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            _toastProgressFill = fillGo.AddComponent<Image>();
            _toastProgressFill.color = new Color(1f, 0.80f, 0.22f, 1f);
            _toastProgressFill.type = Image.Type.Filled;
            _toastProgressFill.fillMethod = Image.FillMethod.Horizontal;
            _toastProgressFill.raycastTarget = false;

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

            // Smooth bar fade (skip write when settled)
            float targetAlpha = (_promptsVisible && ModConfig.ShowButtonPrompts.Value) ? 1f : 0f;
            if (Mathf.Abs(_barGroup.alpha - targetAlpha) > 0.001f)
            {
                _barGroup.alpha = Mathf.MoveTowards(_barGroup.alpha, targetAlpha, dt * 6f);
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
            if (!_isProgressToastActive && _toastTimer > 0f)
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
                HideFocusFrame();
                ResetInlineBadges();
                SetVirtualCursorVisible(false, Vector2.zero);
            }
        }

        public void SetPrompts(params PromptEntry[] entries)
        {
            if (entries == null || entries.Length == 0)
            {
                if (_lastPrompts.Length > 0)
                {
                    ClearBarItems();
                    _lastPrompts = System.Array.Empty<PromptEntry>();
                }
                return;
            }

            // Zero-allocation equality check against last rendered prompts
            if (_lastPrompts.Length == entries.Length)
            {
                bool same = true;
                for (int i = 0; i < entries.Length; i++)
                {
                    if (_lastPrompts[i].Icon != entries[i].Icon || !string.Equals(_lastPrompts[i].Label, entries[i].Label, System.StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
                if (same) return;
            }

            _lastPrompts = (PromptEntry[])entries.Clone();

            ClearBarItems();
            Font font = ChineseFontHelper.GetUnityFont();

            foreach (var entry in entries)
            {
                var item = new GameObject("PromptItem");
                item.transform.SetParent(_barContainer, false);

                var h = item.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 7f;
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
                iconLe.preferredWidth = isWide ? 42f : 28f;
                iconLe.preferredHeight = 28f;

                var textGo = new GameObject("Label");
                textGo.transform.SetParent(item.transform, false);
                var txt = textGo.AddComponent<Text>();
                txt.font = font;
                txt.fontSize = 20;
                txt.fontStyle = FontStyle.Bold;
                txt.text = entry.Label;
                txt.color = new Color(0.96f, 0.94f, 0.89f, 1f);
                txt.alignment = TextAnchor.MiddleLeft;
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.raycastTarget = false;

                var shadow = textGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
                shadow.effectDistance = new Vector2(1f, -1f);

                _barItems.Add(item);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_barContainer);
        }

        private void ClearBarItems()
        {
            foreach (var item in _barItems)
            {
                if (item != null) Destroy(item);
            }
            _barItems.Clear();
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
            _isProgressToastActive = false;
            _toastText.text = message;
            _toastProgressBg.SetActive(false);
            _toastTimer = duration;
            _toastObj.SetActive(true);
        }

        public void ShowProgressToast(string message, float progress01)
        {
            if (_toastObj == null) return;
            _isProgressToastActive = true;
            _toastText.text = message;
            _toastProgressBg.SetActive(true);
            _toastProgressFill.fillAmount = Mathf.Clamp01(progress01);
            _toastObj.SetActive(true);
        }

        public void HideProgressToast()
        {
            if (_toastObj == null) return;
            _isProgressToastActive = false;
            if (_toastTimer <= 0f)
            {
                _toastObj.SetActive(false);
            }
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
