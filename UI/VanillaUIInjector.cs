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
                Transform targetParent = FindHeaderRowParent(uiManager.topHeader, template.transform);

                // Create Icon 1: Quick SL (Restart current battle/node)
                _topSLBattleButton = CreateTopBarSLClone(
                    template,
                    targetParent,
                    "ModQuickSLBattleButton",
                    VanillaArtFactory.GetTopBarSLIconSprite(),
                    "快速 SL（重开本场）",
                    "立即读档并直接重新进入当前战斗/节点，无需重新选地图。\n快捷键：F9 / 手柄 LB + 长按 RB",
                    () => QuickSLModule.Instance?.TryQuickSL(QuickSLMode.RestartCurrentNode));

                // Create Icon 2: SL & Return to Map (Re-pick node)
                _topSLMapButton = CreateTopBarSLClone(
                    template,
                    targetParent,
                    "ModQuickSLMapButton",
                    VanillaArtFactory.GetTopBarSLMapIconSprite(),
                    "SL 并重选节点（返回地图）",
                    "重新加载存档并停留在地图界面，方便重新选择路线。\n快捷键：F8 / 手柄 LB + 长按 LT",
                    () => QuickSLModule.Instance?.TryQuickSL(QuickSLMode.ReturnToMap));

                PositionAfterGoldPill(uiManager.topHeader, targetParent, template.GetComponent<RectTransform>(), _topSLBattleButton.GetComponent<RectTransform>(), _topSLMapButton.GetComponent<RectTransform>());

                Plugin.Log?.LogInfo("VanillaUIInjector: Injected dual Top Bar SL buttons after Gold pill.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"VanillaUIInjector.InjectTopBarSLButton error: {ex}");
            }
        }

        private static Transform FindHeaderRowParent(Transform topHeader, Transform templateTransform)
        {
            // Prefer the container that holds the Gold pill if it has a HorizontalLayoutGroup,
            // otherwise use topHeader (or template's parent) and place via world/local bounds after Gold!
            if (MoneyManager.Instance != null)
            {
                var moneyRNum = AccessTools.Field(typeof(MoneyManager), "moneyRNumber")?.GetValue(MoneyManager.Instance) as Component;
                if (moneyRNum != null)
                {
                    Transform t = moneyRNum.transform;
                    while (t != null && t.parent != null)
                    {
                        if (t.parent.GetComponent<HorizontalLayoutGroup>() != null)
                        {
                            return t.parent;
                        }
                        if (t.parent == topHeader)
                        {
                            return topHeader;
                        }
                        t = t.parent;
                    }
                }
            }
            return templateTransform.parent != null ? templateTransform.parent : topHeader;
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
            // Instantiate inside template's original parent first so RectTransform hierarchy matches,
            // then reparent cleanly while preserving exact visual world size.
            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent);
            clone.name = objName;
            if (parent != template.transform.parent)
            {
                clone.transform.SetParent(parent, worldPositionStays: true);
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

        private static void PositionAfterGoldPill(Transform topHeader, Transform targetParent, RectTransform templateRt, RectTransform btn1Rt, RectTransform btn2Rt)
        {
            var parentRt = targetParent as RectTransform;

            // Measure the EXACT rendered width & height of the vanilla circular TopIconButton in targetParent's local space!
            Vector3[] corners = new Vector3[4];
            float exactLocalW = 64f;
            float exactLocalH = 64f;
            float rowCenterY = 0f;

            if (parentRt != null && templateRt != null)
            {
                templateRt.GetWorldCorners(corners);
                Vector3 bl = parentRt.InverseTransformPoint(corners[0]);
                Vector3 tr = parentRt.InverseTransformPoint(corners[2]);
                exactLocalW = Mathf.Max(24f, Mathf.Abs(tr.x - bl.x));
                exactLocalH = Mathf.Max(24f, Mathf.Abs(tr.y - bl.y));
                rowCenterY = (bl.y + tr.y) * 0.5f;

                // Match exact rendered scale so our buttons are pixel-for-pixel identical in diameter to vanilla buttons!
                MatchRenderedScale(btn1Rt, templateRt, parentRt);
                MatchRenderedScale(btn2Rt, templateRt, parentRt);
            }

            // Case 1: targetParent has a HorizontalLayoutGroup -> put both buttons at the very end (after Gold pill!)
            var layout = targetParent.GetComponent<HorizontalLayoutGroup>();
            if (layout != null)
            {
                btn1Rt.SetAsLastSibling();
                btn2Rt.SetAsLastSibling();
                LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
                return;
            }

            if (parentRt == null) return;

            float maxLocalRight = float.MinValue;

            // Measure every active Image/RectTransform in topHeader that sits on the top-left strip (excluding our new clones)
            var rects = topHeader.GetComponentsInChildren<RectTransform>(false);
            foreach (var r in rects)
            {
                if (r == null || r == topHeader || r == parentRt) continue;
                if (r == btn1Rt || r == btn2Rt || r.IsChildOf(btn1Rt) || r.IsChildOf(btn2Rt)) continue;
                if (r.GetComponent<Image>() == null) continue;
                if (r.rect.width > 600f) continue;

                r.GetWorldCorners(corners);
                Vector3 topRightLocal = parentRt.InverseTransformPoint(corners[2]);
                Vector3 bottomLeftLocal = parentRt.InverseTransformPoint(corners[0]);
                float cy = (topRightLocal.y + bottomLeftLocal.y) * 0.5f;
                if (Mathf.Abs(cy - rowCenterY) < exactLocalH * 1.4f)
                {
                    if (topRightLocal.x > maxLocalRight)
                    {
                        maxLocalRight = topRightLocal.x;
                    }
                }
            }

            if (maxLocalRight == float.MinValue && templateRt != null)
            {
                templateRt.GetWorldCorners(corners);
                maxLocalRight = parentRt.InverseTransformPoint(corners[2]).x;
            }

            float gap = Mathf.Max(10f, exactLocalW * 0.16f);
            btn1Rt.localPosition = new Vector3(maxLocalRight + gap + exactLocalW * 0.5f, rowCenterY, 0f);
            btn2Rt.localPosition = new Vector3(maxLocalRight + gap + exactLocalW * 1.5f + gap, rowCenterY, 0f);
        }

        private static void MatchRenderedScale(RectTransform cloneRt, RectTransform templateRt, RectTransform parentRt)
        {
            if (cloneRt == null || templateRt == null || parentRt == null) return;
            cloneRt.sizeDelta = templateRt.sizeDelta;
            Vector3 tplLossy = templateRt.lossyScale;
            Vector3 parLossy = parentRt.lossyScale;
            float sx = Mathf.Abs(parLossy.x) > 0.0001f ? tplLossy.x / parLossy.x : 1f;
            float sy = Mathf.Abs(parLossy.y) > 0.0001f ? tplLossy.y / parLossy.y : 1f;
            cloneRt.localScale = new Vector3(sx, sy, 1f);
        }

        public static void OnPauseMenuShow(PauseMenu pauseMenu)
        {
            EnsurePauseGamepadButton(pauseMenu);
            _pauseGamepadButton?.Show();
        }

        public static void OnPauseMenuHide(PauseMenu pauseMenu)
        {
            _pauseGamepadButton?.Hide();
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
                _pauseGamepadButton.Setup(img, bubbleGo.transform);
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

    public class PauseModSettingsButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Image _iconImage;
        private Transform _bubble;

        public void Setup(Image iconImage, Transform bubble)
        {
            _iconImage = iconImage;
            _bubble = bubble;
            gameObject.SetActive(false);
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
