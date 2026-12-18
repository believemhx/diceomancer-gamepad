using UI.Tooltip;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Centralizes gamepad-driven TooltipTrigger requests so TooltipSystem's internal stack
    /// never accumulates multiple overlapping tooltips across focus changes or screen transitions.
    /// </summary>
    public static class GamepadTooltipHelper
    {
        private static TooltipTrigger _activeTrigger;

        /// <summary>
        /// Shows the tooltip for <paramref name="trigger"/>, cleanly dismissing any previously
        /// displayed tooltip first (unless the user explicitly locked tooltips via LS / LeftShift).
        /// Calling this repeatedly with the same trigger is a no-op.
        /// </summary>
        public static void Focus(TooltipTrigger trigger)
        {
            if (_activeTrigger == trigger) return;

            Clear();

            if (trigger == null || !trigger.isActiveAndEnabled) return;

            var ts = TooltipSystem.Instance;
            if (ts != null && ts.GetLockStatus()) return;

            _activeTrigger = trigger;
            trigger.SendShowToolTipRequest();
        }

        /// <summary>
        /// Dismisses the currently tracked gamepad tooltip (if any) without overriding an
        /// explicitly locked tooltip.
        /// </summary>
        public static void Clear()
        {
            if (_activeTrigger == null) return;

            var prev = _activeTrigger;
            _activeTrigger = null;

            var ts = TooltipSystem.Instance;
            if (ts != null)
            {
                if (!ts.GetLockStatus())
                {
                    ts.HideAllTooltips();
                }
            }
            else if (prev != null)
            {
                TooltipTrigger.StopShowingTooltipAction?.Invoke(prev);
            }
        }

        /// <summary>
        /// Unconditionally clears any unlocked tooltips (including lingering mouse/card tooltips)
        /// on major mode transitions such as entering PickCard or switching to mouse.
        /// </summary>
        public static void ClearAllUnlocked()
        {
            _activeTrigger = null;
            var ts = TooltipSystem.Instance;
            if (ts != null && !ts.GetLockStatus())
            {
                ts.HideAllTooltips();
            }
        }

        /// <summary>
        /// Hard-clears all tooltips (even previously Shift/LS-locked ones) whenever the active
        /// game screen or overlay transitions so tooltips from an old page never linger on the new page.
        /// </summary>
        public static void ClearOnPageTransition()
        {
            _activeTrigger = null;
            var ts = TooltipSystem.Instance;
            if (ts != null)
            {
                ReflectionHelpers.UnlockTooltipIfLocked();
                ts.HideAllTooltips();
            }
        }
    }
}
