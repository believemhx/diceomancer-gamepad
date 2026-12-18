using System.Collections.Generic;
using System.Linq;
using Command;
using DiceomancerGamepad.Core;
using DiceomancerGamepad.UI;
using UI;
using UnityEngine;
using Utilities.Audio;
using World;
using World.NewMap;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Handles Map traversal & browsing:
    /// - D-Pad / LS: Navigate between attainable next map nodes
    /// - A: Travel to focused node
    /// - X: On-spot short rest (when traveling)
    /// - LB: View player deck, RB: Open Collection/Rule Book
    /// - LT / RT: Pan map left / right
    /// - B: Close map overlay (when viewing map during battle/event)
    /// </summary>
    public class MapNavigator
    {
        private MapNode _focusedNode;

        public void Reset()
        {
            _focusedNode = null;
        }

        public void Update(XboxInputState input, float dt)
        {
            var mv = MapView.Instance;
            var wm = WorldManager.Instance;
            var um = UIManager.Instance;
            if (mv == null || wm == null || um == null) return;

            bool busy = PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy();
            bool traveling = wm.GetCampaignState() == CampaignState.Traveling;

            // Pan map smoothly with LT / RT (and also Left Stick X when just peeking at map during battle/event)
            var scroller = ReflectionHelpers.GetMapScroller(mv);
            if (scroller != null && !busy)
            {
                float relX = ReflectionHelpers.GetScrollNonUIRelX(scroller);
                float pan = 0f;
                if (input.LTHeld) pan -= dt * 0.55f;
                if (input.RTHeld) pan += dt * 0.55f;
                if (!traveling && Mathf.Abs(input.LeftStick.x) > 0.25f) pan += input.LeftStick.x * dt * 0.65f;
                if (Mathf.Abs(pan) > 0.0001f)
                {
                    scroller.SetMapRelX(Mathf.Clamp01(relX + pan));
                }
            }

            if (busy || (MapPlayerTracker.Instance != null && MapPlayerTracker.Instance.isMovingOnMap))
            {
                PromptHUD.Instance?.HideFocusFrame();
                return;
            }

            // Close map if opened as a peek overlay (not traveling)
            if (!traveling && (input.BDown || input.ViewDown))
            {
                um.MapButton();
                return;
            }

            // Quick top-bar shortcuts
            if (input.LBDown)
            {
                um.PlayerDeckButton();
                return;
            }

            if (input.RBDown)
            {
                um.PlayerBookButton();
                return;
            }

            if (traveling && input.XDown)
            {
                wm.TakeOnSpotRest();
                return;
            }

            if (input.YDown)
            {
                BattleNavigator.TryActivateTheOneDice();
                return;
            }

            // Collect attainable nodes when traveling
            List<MapNode> candidates = CollectAttainableNodes(mv, traveling);
            if (candidates.Count == 0)
            {
                PromptHUD.Instance?.HideFocusFrame();
                PromptHUD.Instance?.SetPrompts(
                    new PromptEntry(XboxIcon.LT, "左移地图"),
                    new PromptEntry(XboxIcon.RT, "右移地图"),
                    new PromptEntry(XboxIcon.LB, "牌库"),
                    new PromptEntry(XboxIcon.RB, "图鉴"),
                    traveling ? new PromptEntry(XboxIcon.X, "原地休整") : new PromptEntry(XboxIcon.B, "关闭地图")
                );
                return;
            }

            if (_focusedNode == null || !candidates.Contains(_focusedNode))
            {
                _focusedNode = candidates[0];
            }

            if (input.NavPulse != Vector2Int.zero)
            {
                MapNode next = SpatialNavigator.FindNext(candidates, _focusedNode, input.NavPulse, n => SpatialNavigator.WorldToScreen(n.transform.position));
                // If spatial direction didn't move (e.g. pressing Up/Down on horizontal pair or Left/Right on vertical fork), cycle smoothly!
                if ((next == null || next == _focusedNode) && candidates.Count > 1)
                {
                    int curIdx = candidates.IndexOf(_focusedNode);
                    int step = (input.NavPulse.x != 0) ? input.NavPulse.x : -input.NavPulse.y;
                    next = candidates[(curIdx + step + candidates.Count) % candidates.Count];
                }
                if (next != null && next != _focusedNode)
                {
                    _focusedNode = next;
                    AudioManager.Instance?.PlaySFXOnce("UIButtonHover");
                }
            }

            if (_focusedNode != null)
            {
                Vector2 sp = SpatialNavigator.WorldToScreen(_focusedNode.transform.position);
                // Auto-pan if selected node is off-screen horizontally
                if (scroller != null)
                {
                    float relX = ReflectionHelpers.GetScrollNonUIRelX(scroller);
                    if (sp.x < Screen.width * 0.14f)
                        scroller.SetMapRelX(Mathf.Clamp01(relX - dt * 0.8f));
                    else if (sp.x > Screen.width * 0.86f)
                        scroller.SetMapRelX(Mathf.Clamp01(relX + dt * 0.8f));
                }

                PromptHUD.Instance?.ShowFocusAtWorldPoint(_focusedNode.transform.position, new Vector2(105f, 105f), XboxIcon.A);

                if (traveling && input.ADown)
                {
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    MapPlayerTracker.Instance?.SelectNode(_focusedNode);
                }
            }

            PromptHUD.Instance?.SetPrompts(
                new PromptEntry(XboxIcon.DPad, "选路线"),
                new PromptEntry(XboxIcon.A, "前往节点"),
                new PromptEntry(XboxIcon.X, "原地休整"),
                new PromptEntry(XboxIcon.LB, "牌库"),
                new PromptEntry(XboxIcon.RB, "图鉴"),
                new PromptEntry(XboxIcon.LT, "左移"),
                new PromptEntry(XboxIcon.RT, "右移")
            );
        }

        private List<MapNode> CollectAttainableNodes(MapView mv, bool traveling)
        {
            var list = new List<MapNode>();
            var allNodes = ReflectionHelpers.GetMapNodes(mv);
            if (allNodes == null || allNodes.Count == 0) return list;

            if (traveling)
            {
                foreach (var n in allNodes)
                {
                    if (n != null && n.gameObject.activeInHierarchy && n.attainable && !n.locked)
                    {
                        list.Add(n);
                    }
                }
            }

            return list.OrderBy(n => n.transform.position.x).ThenByDescending(n => n.transform.position.y).ToList();
        }
    }
}
