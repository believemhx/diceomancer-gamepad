using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using DiceomancerGamepad.Core;
using HarmonyLib;
using TMPro;
using UI;
using UI.Buttons;
using UI.Tooltip;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Utilities;
using Utilities.Audio;
using World;

namespace DiceomancerGamepad.UI
{
    /// <summary>
    /// Injects native-styled buttons directly into Diceomancer's vanilla UI:
    /// 1. Top-left header bar (placed cleanly AFTER the Gold pill):
    ///    - Icon 1: Quick SL (Restart current battle/node directly)
    ///    - Icon 2: SL & Return to Map (Re-pick map node)
    /// 2. ESC Pause Menu: a hand-drawn Xbox Gamepad icon button right next to the ladybug ReportBugButton.
    /// </summary>
    public static class VanillaUIInjector
    {
        private static readonly System.Reflection.FieldInfo PmReportBugField =
            AccessTools.Field(typeof(PauseMenu), "reportBugButton");

        private static GameObject _topSLBattleButton;
        private static GameObject _topSLMapButton;
        private static PauseModSettingsButton _pauseGamepadButton;

        public static GameObject TopSLBattleButton => _topSLBattleButton;
        public static GameObject TopSLMapButton => _topSLMapButton;
        public static GameObject PauseGamepadButtonObject => _pauseGamepadButton != null ? _pauseGamepadButton.gameObject : null;

        public static void InjectTopBarSLButton(UIManager uiManager)
        {
            try
            {
                if (uiManager == null || uiManager.topHeader == null) return;
                if (_topSLBattleButton != null && _topSLMapButton != null) return;

                // Keep top bar clean in Prologue / TheWorldBetween where SL is not applicable
                if (WorldManager.Instance != null && WorldManager.Instance.currentGeneratedChapterMap != null)
                {
                    var ch = WorldManager.Instance.currentGeneratedChapterMap.chapterMapName;
                    if (ch == World.ChapterMapGenerator.ChapterMapName.Prologue ||
                        ch == World.ChapterMapGenerator.ChapterMapName.TheWorldBetween)
                    {
                        return;
                    }
                }

                var existingButtons = uiManager.topHeader.GetComponentsInChildren<TopIconButton>(true)
                    .Where(b => b != null && b.gameObject.activeSelf)
                    .OrderBy(b => b.transform.position.x)
                    .ToList();

                if (existingButtons.Count == 0)
                {
                    Plugin.Log?.LogWarning("VanillaUIInjector: No TopIconButton found under topHeader.");
                    return;
                }

                TopIconButton template = existingButtons[existingButtons.Count - 1];
                TopIconButton prevTemplate = existingButtons.Count >= 2 ? existingButtons[existingButtons.Count - 2] : null;
                Transform templateParent = template.transform.parent != null ? template.transform.parent : uiManager.topHeader;

                // Always keep SL clones in the exact same parent as the vanilla TopIconButtons
                // so scale, anchors, pivot, and top-header animations match 1:1.
                _topSLBattleButton = CreateTopBarSLClone(
                    template,
                    templateParent,
                    "ModQuickSLBattleButton",
                    VanillaArtFactory.GetTopBarSLIconSprite(),
                    "快速 SL（重开本场）",
                    "立即读档并直接重新进入当前战斗/节点，无需重新选地图。\n快捷键：F9 / 手柄 LB + 长按 RB",
                    () => QuickSLModule.Instance?.TryQuickSL(QuickSLMode.RestartCurrentNode));

                _topSLMapButton = CreateTopBarSLClone(
                    template,
                    templateParent,
                    "ModQuickSLMapButton",
                    VanillaArtFactory.GetTopBarSLMapIconSprite(),
                    "SL 并重选节点（返回地图）",
                    "重新加载存档并停留在地图界面，方便重新选择路线。\n快捷键：F8 / 手柄 LB + 长按 LT",
                    () => QuickSLModule.Instance?.TryQuickSL(QuickSLMode.ReturnToMap));

                SetupTopBarAlignment(
                    uiManager.topHeader,
                    templateParent,
                    template.GetComponent<RectTransform>(),
                    prevTemplate != null ? prevTemplate.GetComponent<RectTransform>() : null,
                    _topSLBattleButton.GetComponent<RectTransform>(),
                    _topSLMapButton.GetComponent<RectTransform>());

                Plugin.Log?.LogInfo("VanillaUIInjector: Injected dual Top Bar SL buttons after Gold pill.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"VanillaUIInjector.InjectTopBarSLButton error: {ex}");
            }
        }

        private static RectTransform FindGoldPillRect(Transform topHeader, RectTransform templateRt)
        {
            if (MoneyManager.Instance != null)
            {
                var moneyRNum = AccessTools.Field(typeof(MoneyManager), "moneyRNumber")?.GetValue(MoneyManager.Instance) as Component;
                if (moneyRNum != null)
                {
                    // Walk upward from moneyRNumber to find the Gold pill's capsule background Image
                    Transform cur = moneyRNum.transform;
                    RectTransform bestCandidate = null;
                    while (cur != null && cur != topHeader)
                    {
                        var rt = cur as RectTransform;
                        var img = cur.GetComponent<Image>();
                        if (rt != null && img != null && rt.rect.width < 450f && rt.rect.height < 220f)
                        {
                            bestCandidate = rt;
                        }
                        cur = cur.parent;
                    }
                    if (bestCandidate != null) return bestCandidate;
                    if (moneyRNum.transform.parent is RectTransform parentRt) return parentRt;
                }
            }
            return null;
        }

        private static GameObject CreateTopBarSLClone(
            TopIconButton template,
            Transform parent,
            string objName,
            Sprite fgSprite,
            string tooltipTitle,
            string tooltipDesc,
            Action onClick)
        {
            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            clone.name = objName;

            var cloneRt = clone.GetComponent<RectTransform>();
            var tplRt = template.GetComponent<RectTransform>();
            if (cloneRt != null && tplRt != null)
            {
                cloneRt.anchorMin = tplRt.anchorMin;
                cloneRt.anchorMax = tplRt.anchorMax;
                cloneRt.pivot = tplRt.pivot;
                cloneRt.sizeDelta = tplRt.sizeDelta;
                cloneRt.localScale = tplRt.localScale;
                cloneRt.localRotation = tplRt.localRotation;
            }

            var oldTopIcon = clone.GetComponent<TopIconButton>();
            TooltipTrigger trigger = clone.GetComponentInChildren<TooltipTrigger>(true);
            if (oldTopIcon != null)
            {
                UnityEngine.Object.DestroyImmediate(oldTopIcon);
            }

            var slComp = clone.AddComponent<QuickSLTopButton>();
            slComp.Initialize(trigger, clone.GetComponent<RectTransform>(), tooltipTitle, tooltipDesc);

            // Replace inner icon sprite while keeping original hand-drawn brown wooden medallion background
            var images = clone.GetComponentsInChildren<Image>(true);
            if (images.Length >= 2)
            {
                Image iconImg = images[images.Length - 1];
                iconImg.sprite = fgSprite;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
            }
            else if (images.Length == 1)
            {
                var fg = new GameObject("SLIcon");
                fg.transform.SetParent(clone.transform, false);
                var fgRect = fg.AddComponent<RectTransform>();
                fgRect.anchorMin = new Vector2(0.16f, 0.16f);
                fgRect.anchorMax = new Vector2(0.84f, 0.84f);
                fgRect.offsetMin = Vector2.zero;
                fgRect.offsetMax = Vector2.zero;
                var fgImg = fg.AddComponent<Image>();
                fgImg.sprite = fgSprite;
                fgImg.preserveAspect = true;
                fgImg.raycastTarget = false;
            }

            var btn = clone.GetComponent<Button>() ?? clone.GetComponentInChildren<Button>(true);
            if (btn != null)
            {
                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    onClick?.Invoke();
                });
            }

            return clone;
        }

        private static void SetupTopBarAlignment(
            Transform topHeader,
            Transform templateParent,
            RectTransform templateRt,
            RectTransform prevTemplateRt,
            RectTransform btn1Rt,
            RectTransform btn2Rt)
        {
            if (templateRt == null || btn1Rt == null || btn2Rt == null) return;

            RectTransform goldPillRt = FindGoldPillRect(topHeader, templateRt);
            var hLayout = templateParent != null ? templateParent.GetComponent<HorizontalLayoutGroup>() : null;

            // Case 1: Both template buttons AND the Gold pill live inside the SAME HorizontalLayoutGroup ->
            // simply placing our buttons as last siblings lets Unity's own layout group align them identically!
            if (hLayout != null && goldPillRt != null && goldPillRt.IsChildOf(templateParent))
            {
                btn1Rt.SetAsLastSibling();
                btn2Rt.SetAsLastSibling();
                if (templateParent is RectTransform pRt)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(pRt);
                }
                return;
            }

            // Case 2: Separate containers or manual positioning -> bypass any local HorizontalLayoutGroup
            // on templateParent and continuously align both buttons' exact visual centers to templateRt's
            // centerline right after the Gold pill!
            if (hLayout != null)
            {
                var le1 = btn1Rt.GetComponent<LayoutElement>() ?? btn1Rt.gameObject.AddComponent<LayoutElement>();
                le1.ignoreLayout = true;
                var le2 = btn2Rt.GetComponent<LayoutElement>() ?? btn2Rt.gameObject.AddComponent<LayoutElement>();
                le2.ignoreLayout = true;
            }

            var aligner = btn1Rt.gameObject.AddComponent<TopBarSLAligner>();
            aligner.Initialize(topHeader, templateRt, prevTemplateRt, goldPillRt, btn1Rt, btn2Rt);
            aligner.AlignNow();
        }

        public static void OnPauseMenuShow(PauseMenu pauseMenu)
        {
            // Guard: PauseMenu.ShowPauseMenu() returns early without opening when a command is busy!
            if (pauseMenu == null || !pauseMenu.isPauseMenuShowing) return;
            EnsurePauseGamepadButton(pauseMenu);
            _pauseGamepadButton?.Show();
        }

        public static void OnPauseMenuHide(PauseMenu pauseMenu)
        {
            _pauseGamepadButton?.Hide();
            if (ModSettingsMenu.Instance != null && ModSettingsMenu.Instance.IsOpen)
            {
                ModSettingsMenu.Instance.Close();
            }
        }

        private static void EnsurePauseGamepadButton(PauseMenu pauseMenu)
        {
            try
            {
                if (pauseMenu == null) return;
                if (_pauseGamepadButton != null) return;

                var bugBtn = PmReportBugField?.GetValue(pauseMenu) as ReportBugButton;
                if (bugBtn == null)
                {
                    bugBtn = pauseMenu.GetComponentInChildren<ReportBugButton>(true);
                }
                if (bugBtn == null) return;

                var bugRt = bugBtn.GetComponent<RectTransform>();
                var go = new GameObject("ModGamepadPauseButton");
                go.transform.SetParent(bugBtn.transform.parent, false);

                var rt = go.AddComponent<RectTransform>();
                rt.anchorMin = bugRt.anchorMin;
                rt.anchorMax = bugRt.anchorMax;
                rt.pivot = bugRt.pivot;
                rt.sizeDelta = new Vector2(Mathf.Max(68f, bugRt.rect.width), Mathf.Max(68f, bugRt.rect.height));
                rt.anchoredPosition = bugRt.anchoredPosition + new Vector2(rt.sizeDelta.x + 22f, 2f);
                rt.localScale = bugRt.localScale;

                var img = go.AddComponent<Image>();
                img.sprite = VanillaArtFactory.GetPauseGamepadSprite(false);
                img.preserveAspect = true;

                // Matching hover speech bubble above the gamepad icon
                var bubbleGo = new GameObject("HoverBubble");
                bubbleGo.transform.SetParent(go.transform, false);
                var bRt = bubbleGo.AddComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0.5f, 1f);
                bRt.anchorMax = new Vector2(0.5f, 1f);
                bRt.pivot = new Vector2(0.5f, 0f);
                bRt.anchoredPosition = new Vector2(0f, 8f);
                bRt.sizeDelta = new Vector2(210f, 44f);

                var bImg = bubbleGo.AddComponent<Image>();
                bImg.sprite = VanillaArtFactory.GetSpeechBubbleSprite();
                bImg.type = Image.Type.Sliced;
                bImg.raycastTarget = false;

                var txtGo = new GameObject("Label");
                txtGo.transform.SetParent(bubbleGo.transform, false);
                var tRt = txtGo.AddComponent<RectTransform>();
                tRt.anchorMin = Vector2.zero;
                tRt.anchorMax = Vector2.one;
                tRt.offsetMin = new Vector2(8f, 4f);
                tRt.offsetMax = new Vector2(-8f, -4f);

                var tmpFont = ChineseFontHelper.GetTmpFont();
                if (tmpFont != null)
                {
                    var tmp = txtGo.AddComponent<TextMeshProUGUI>();
                    tmp.font = tmpFont;
                    tmp.fontSize = 18;
                    tmp.text = "手柄 & Mod 设置";
                    tmp.color = VanillaArtFactory.InkDark;
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.raycastTarget = false;
                }
                else
                {
                    var txt = txtGo.AddComponent<Text>();
                    txt.font = ChineseFontHelper.GetUnityFont();
                    txt.fontSize = 18;
                    txt.fontStyle = FontStyle.Bold;
                    txt.text = "手柄 & Mod 设置";
                    txt.color = VanillaArtFactory.InkDark;
                    txt.alignment = TextAnchor.MiddleCenter;
                    txt.raycastTarget = false;
                }

                bubbleGo.SetActive(false);

                var btn = go.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.targetGraphic = img;
                btn.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    ModSettingsMenu.Instance?.Open();
                });

                _pauseGamepadButton = go.AddComponent<PauseModSettingsButton>();
                _pauseGamepadButton.Setup(pauseMenu, img, bubbleGo.transform);
                Plugin.Log?.LogInfo("VanillaUIInjector: Injected PauseMenu gamepad settings icon beside ladybug.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"VanillaUIInjector.EnsurePauseGamepadButton error: {ex}");
            }
        }
    }

    public class QuickSLTopButton : MonoBehaviour, IHaveTooltip
    {
        private TooltipTrigger _tooltipTrigger;
        private RectTransform _rectTransform;
        private string _title;
        private string _desc;

        public void Initialize(TooltipTrigger trigger, RectTransform rt, string title, string desc)
        {
            _tooltipTrigger = trigger;
            _rectTransform = rt;
            _title = title;
            _desc = desc;
            if (_tooltipTrigger != null)
            {
                _tooltipTrigger.TooltipOwner = this;
            }
        }

        private void Start()
        {
            if (_tooltipTrigger != null)
            {
                _tooltipTrigger.TooltipOwner = this;
            }
        }

        public TooltipInfoPack GetTooltipInfoPack()
        {
            return new TooltipInfoPack
            {
                tooltipInfoList = new List<TooltipInfo>
                {
                    new TooltipInfo
                    {
                        tooltipName = _title ?? "快捷 SL",
                        content = _desc ?? ""
                    }
                }
            };
        }

        public Bounds GetTooltipOwnerBounds()
        {
            return _rectTransform != null ? DitwUtil.GetBounds(_rectTransform) : new Bounds(transform.position, Vector3.one);
        }
    }

    public class TopBarSLAligner : MonoBehaviour
    {
        private Transform _topHeader;
        private RectTransform _templateRt;
        private RectTransform _prevTemplateRt;
        private RectTransform _goldPillRt;
        private RectTransform _btn1Rt;
        private RectTransform _btn2Rt;
        private readonly Vector3[] _corners = new Vector3[4];
        private Vector3 _lastTplPos;
        private Vector3 _lastGoldPos;
        private int _lastScreenW;
        private int _lastScreenH;
        private int _warmupFrames;

        public void Initialize(
            Transform topHeader,
            RectTransform templateRt,
            RectTransform prevTemplateRt,
            RectTransform goldPillRt,
            RectTransform btn1Rt,
            RectTransform btn2Rt)
        {
            _topHeader = topHeader;
            _templateRt = templateRt;
            _prevTemplateRt = prevTemplateRt;
            _goldPillRt = goldPillRt;
            _btn1Rt = btn1Rt;
            _btn2Rt = btn2Rt;
            _warmupFrames = 12;
        }

        private void LateUpdate()
        {
            if (_templateRt == null || _btn1Rt == null || _btn2Rt == null) return;

            bool needsAlign = _warmupFrames > 0
                || Screen.width != _lastScreenW
                || Screen.height != _lastScreenH
                || (_templateRt.position - _lastTplPos).sqrMagnitude > 0.0001f
                || (_goldPillRt != null && (_goldPillRt.position - _lastGoldPos).sqrMagnitude > 0.0001f);

            if (!needsAlign) return;
            if (_warmupFrames > 0) _warmupFrames--;

            AlignNow();
        }

        public void AlignNow()
        {
            if (_templateRt == null || _btn1Rt == null || _btn2Rt == null) return;

            // Keep size & scale locked to template
            _btn1Rt.sizeDelta = _templateRt.sizeDelta;
            _btn1Rt.localScale = _templateRt.localScale;
            _btn2Rt.sizeDelta = _templateRt.sizeDelta;
            _btn2Rt.localScale = _templateRt.localScale;

            _templateRt.GetWorldCorners(_corners);
            Vector3 tplBL = _corners[0];
            Vector3 tplTR = _corners[2];
            float exactW = Mathf.Abs(tplTR.x - tplBL.x);
            float exactH = Mathf.Abs(tplTR.y - tplBL.y);
            if (exactW < 0.0001f) return;

            float rowCenterY = (tplBL.y + tplTR.y) * 0.5f;
            float rowZ = _templateRt.position.z;

            // Measure exact native gap between adjacent circular TopIconButtons
            float gap = exactW * 0.16f;
            if (_prevTemplateRt != null)
            {
                _prevTemplateRt.GetWorldCorners(_corners);
                float measuredGap = tplBL.x - _corners[2].x;
                if (measuredGap > exactW * 0.04f && measuredGap < exactW * 0.6f)
                {
                    gap = measuredGap;
                }
            }

            // Find the exact right edge of the Gold pill in world space
            float rightEdgeX = tplTR.x;
            if (_goldPillRt != null && _goldPillRt.gameObject.activeInHierarchy)
            {
                _goldPillRt.GetWorldCorners(_corners);
                if (_corners[2].x > rightEdgeX)
                {
                    rightEdgeX = _corners[2].x;
                }
            }
            else if (_topHeader != null)
            {
                // Fallback: rightmost active Image aligned on the same horizontal centerline near the top-left strip
                float maxAllowedX = tplTR.x + exactW * 8f;
                var rects = _topHeader.GetComponentsInChildren<RectTransform>(false);
                foreach (var r in rects)
                {
                    if (r == null || r == _topHeader || r == _btn1Rt || r == _btn2Rt) continue;
                    if (r.IsChildOf(_btn1Rt) || r.IsChildOf(_btn2Rt)) continue;
                    if (r.GetComponent<Image>() == null) continue;
                    if (r.rect.width > 500f) continue;

                    r.GetWorldCorners(_corners);
                    float cy = (_corners[0].y + _corners[2].y) * 0.5f;
                    if (Mathf.Abs(cy - rowCenterY) < exactH * 0.55f && _corners[2].x > rightEdgeX && _corners[2].x <= maxAllowedX)
                    {
                        rightEdgeX = _corners[2].x;
                    }
                }
            }

            Vector3 targetCenter1 = new Vector3(rightEdgeX + gap + exactW * 0.5f, rowCenterY, rowZ);
            Vector3 targetCenter2 = new Vector3(rightEdgeX + gap + exactW + gap + exactW * 0.5f, rowCenterY, rowZ);

            PlaceVisualCenterAt(_btn1Rt, targetCenter1);
            PlaceVisualCenterAt(_btn2Rt, targetCenter2);

            _lastTplPos = _templateRt.position;
            _lastGoldPos = _goldPillRt != null ? _goldPillRt.position : Vector3.zero;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
        }

        private void PlaceVisualCenterAt(RectTransform rt, Vector3 targetWorldCenter)
        {
            rt.GetWorldCorners(_corners);
            Vector3 currentCenter = (_corners[0] + _corners[2]) * 0.5f;
            Vector3 delta = targetWorldCenter - currentCenter;
            delta.z = 0f;
            rt.position += delta;
        }
    }

    public class PauseModSettingsButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private PauseMenu _pauseMenu;
        private Image _iconImage;
        private Transform _bubble;

        public void Setup(PauseMenu pauseMenu, Image iconImage, Transform bubble)
        {
            _pauseMenu = pauseMenu;
            _iconImage = iconImage;
            _bubble = bubble;
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            // Never allow this icon to stay visible outside an actively open PauseMenu!
            if (_pauseMenu == null || !_pauseMenu.isPauseMenuShowing)
            {
                Hide();
            }
        }

        public void Show()
        {
            if (_iconImage != null)
            {
                _iconImage.DOKill();
                _iconImage.color = Color.clear;
                DOTween.To(() => _iconImage.color, c => _iconImage.color = c, Color.white, 0.2f).SetUpdate(true);
            }
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
            HideBubble();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_iconImage != null)
            {
                _iconImage.sprite = VanillaArtFactory.GetPauseGamepadSprite(true);
                _iconImage.transform.DOKill();
                _iconImage.transform.DOScale(1.12f, 0.14f).SetUpdate(true).SetEase(Ease.OutBack);
            }
            if (_bubble != null)
            {
                _bubble.DOKill();
                _bubble.localScale = Vector3.zero;
                _bubble.gameObject.SetActive(true);
                _bubble.DOScale(Vector3.one, 0.2f).SetUpdate(true).SetEase(Ease.OutBack);
            }
            AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            HideBubble();
        }

        private void HideBubble()
        {
            if (_iconImage != null)
            {
                _iconImage.sprite = VanillaArtFactory.GetPauseGamepadSprite(false);
                _iconImage.transform.DOKill();
                _iconImage.transform.DOScale(1f, 0.14f).SetUpdate(true);
            }
            if (_bubble != null && _bubble.gameObject.activeSelf)
            {
                _bubble.DOKill();
                _bubble.DOScale(Vector3.zero, 0.15f).SetUpdate(true).SetEase(Ease.InQuint)
                    .OnComplete(() =>
                    {
                        if (_bubble != null) _bubble.gameObject.SetActive(false);
                    });
            }
        }
    }
}
