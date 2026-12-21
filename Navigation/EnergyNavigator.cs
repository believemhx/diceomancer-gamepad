using System.Collections.Generic;
using Career;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using HarmonyLib;
using SmallGames.WorldBetween;
using SmallGames.WorldBetween.SubGame;
using UnityEngine;
using UnityEngine.UI;

namespace DiceomancerGamepad.Navigation
{
    [HarmonyPatch]
    internal static class EnergyNavigator
    {
        private static SubSmallGameChooseColor _panel;
        private static Button _submit, _cancel;
        private static readonly List<ChooseColorEOrbForSubGame> Orbs = new();
        private static int _index;
        private static float _readyAt;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SubSmallGameChooseColor), "ShowSubSmallGame")]
        private static void OnShow(SubSmallGameChooseColor __instance, Button ___submitButton,
            List<ChooseColorEOrbForSubGame> ____orbs)
        {
            _panel = __instance;
            _submit = ___submitButton;
            _cancel = PanelNavigator.FindButton(__instance, "LeaveSubSmallGameByCancel");
            _index = 0;
            _readyAt = Time.unscaledTime + 0.25f;
            Orbs.Clear();
            foreach (var orb in ____orbs)
                if (orb != null && orb.homePedestal != null && orb.colorEState != ColorEState.Locked)
                    Orbs.Add(orb);
            // Keep navigation order stable when an orb moves into a slot.
            Orbs.Sort((a, b) => a.homePedestal.transform.position.x.CompareTo(b.homePedestal.transform.position.x));
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SubSmallGameChooseColor), "HideSubSmallGame")]
        private static void OnHide(SubSmallGameChooseColor __instance)
        {
            if (_panel != __instance) return;
            _panel = null;
            _submit = _cancel = null;
            Orbs.Clear();
            PromptHUD.Instance?.ResetInlineBadges();
            ClearFocus();
        }

        private static void ClearFocus()
        {
            GamepadTooltipHelper.Clear();
            PromptHUD.Instance?.HideFocusFrame();
            PromptHUD.Instance?.HideModeHintBanner();
        }

        public static bool TryUpdate(XboxInputState input)
        {
            if (_panel == null || !_panel.isActiveAndEnabled) return false;
            var hud = PromptHUD.Instance;
            int step = input.NavPulse.x != 0 ? input.NavPulse.x : -input.NavPulse.y;
            ChooseColorEOrbForSubGame orb = null;
            for (int i = 0; i < Orbs.Count; i++)
            {
                _index = (_index + step + Orbs.Count) % Orbs.Count;
                var candidate = Orbs[_index];
                if (candidate != null && candidate.initialized && candidate.gameObject.activeInHierarchy)
                {
                    orb = candidate;
                    break;
                }
                if (step == 0) step = 1;
            }
            if (orb != null)
            {
                hud?.ShowFocusAtWorldBounds(orb.GetTooltipOwnerBounds(), orb.transform.position, new Vector2(76f, 76f));
                GamepadTooltipHelper.Focus(orb.GetComponent<global::UI.Tooltip.TooltipTrigger>());
            }
            else ClearFocus();
            if (_cancel == null || !_cancel.isActiveAndEnabled)
                _cancel = PanelNavigator.FindButton(_panel, "LeaveSubSmallGameByCancel");
            hud?.HideModeHintBanner();
            hud?.BeginInlineBadges();
            if (_submit != null && _submit.isActiveAndEnabled)
                hud?.PlaceInlineBadgeOnTransform(_submit.transform, XboxIcon.Y, BadgeAnchor.BottomRight, -4f);
            if (_cancel != null && _cancel.isActiveAndEnabled)
                hud?.PlaceInlineBadgeOnTransform(_cancel.transform, XboxIcon.B, BadgeAnchor.BottomRight, -4f);
            hud?.EndInlineBadges();

            if (Time.unscaledTime < _readyAt) return true;
            if (input.BDown)
            {
                ClearFocus();
                _panel.LeaveSubSmallGameByCancel();
            }
            else if (input.YDown)
            {
                if (_submit != null && _submit.isActiveAndEnabled && _submit.IsInteractable())
                {
                    ClearFocus();
                    _submit.onClick.Invoke();
                }
                else hud?.ShowToast("请先选满能量槽", 1f);
            }
            else if (input.ADown && orb != null)
            {
                if (orb.colorEState != ColorEState.Free)
                {
                    hud?.ShowToast("此能量必须保留", 1f);
                    return true;
                }

                OrbHolderForSubGame destination = null;
                foreach (var slot in _panel.chooseColorESlots)
                {
                    if (slot.GetOrb() == orb)
                    {
                        destination = orb.homePedestal;
                        break;
                    }
                    if (destination == null && !slot.GetHasOrb()) destination = slot;
                }
                if (destination == null || destination.GetHasOrb())
                {
                    hud?.ShowToast("能量槽已满，请先取回一颗", 1f);
                    return true;
                }

                // Vanilla release finds the nearest empty holder, removes the old
                // assignment and refreshes the deck preview after its 0.2s tween.
                _readyAt = Time.unscaledTime + 0.25f;
                GamepadTooltipHelper.Clear();
                orb.transform.position = destination.orbHolder.position;
                orb.OnMouseUp();
            }
            return true;
        }
    }
}
