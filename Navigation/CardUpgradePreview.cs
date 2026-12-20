using System.Collections.Generic;
using Card;
using Combat;
using DiceomancerGamepad.UI;
using HarmonyLib;
using UI.Tooltip;
using UnityEngine;

namespace DiceomancerGamepad.Navigation
{
    [HarmonyPatch(typeof(CardBase), nameof(CardBase.GetTooltipInfoPack))]
    internal static class CardUpgradePreview
    {
        private static CardBase _source;
        private static CardInfo _upgraded;
        private static bool _available;
        private static int _frame;

        // The native tooltip owns the preview object. Only replace the focused
        // card's preview data, never the card in the reward or selection pool.
        [HarmonyPostfix]
        private static void Postfix(CardBase __instance, TooltipInfoPack __result)
        {
            if (!_available || __instance != _source || __result == null) return;
            __result.hasCard = true;
            __result.cardInfos = new List<CardInfo> { _upgraded };
        }

        public static void Focus(CardBase card, bool held)
        {
            _frame = Time.frameCount;
            if (_source != card || !held) Clear();
            if (held && _source == null && CardManager.Instance != null)
            {
                GamepadTooltipHelper.ClearOnPageTransition();
                _source = card;
                if (card.cardUpgradeInfo.isUpgraded)
                    PromptHUD.Instance?.ShowToast("这张牌已升级", 0.8f);
                else
                {
                    var result = CardManager.Instance.GetUpgradeCardInfo(card.GetCardDeepCopyInfo(), card.cardUpgradeInfo, true);
                    _available = result.Item1;
                    if (_available) _upgraded = result.Item2;
                    else PromptHUD.Instance?.ShowToast("这张牌不能升级", 0.8f);
                }
            }
            GamepadTooltipHelper.Focus(card.GetTooltipTrigger());
        }

        public static void EndFrame()
        {
            if (_frame != Time.frameCount) Clear();
        }

        public static void Clear()
        {
            if (ReferenceEquals(_source, null)) return;
            _source = null;
            _available = false;
            _upgraded = default;
            GamepadTooltipHelper.Clear();
        }
    }
}
