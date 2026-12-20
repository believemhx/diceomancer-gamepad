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
        private MapNode _hoveredNode;
        private MapNode _lastCurrentNode;
        private int _lastPathCount = -1;
        private bool _needsHeroFrame = true;
        private float _heroFrameElapsed;
        private bool _hasSmoothTarget;
        private float _smoothTargetRelX;
        private float _relXVelocity;

        public void Reset()
        {
            ClearNodeHover();
            _focusedNode = null;
            _lastCurrentNode = null;
            _lastPathCount = -1;
            _needsHeroFrame = true;
            _heroFrameElapsed = 0f;
            _hasSmoothTarget = false;
            _relXVelocity = 0f;
        }

        private void ClearNodeHover()
        {
            if (_hoveredNode != null)
            {
                ReflectionHelpers.MapNodeHoverExit(_hoveredNode);
                _hoveredNode = null;
            }
        }

        private void SetNodeHover(MapNode node)
        {
            if (_hoveredNode == node) return;
            ClearNodeHover();
            if (node != null)
            {
                ReflectionHelpers.MapNodeHoverEnter(node);
                _hoveredNode = node;
            }
        }

        public void Update(XboxInputState input, float dt)
        {
            var mv = MapView.Instance;
            var wm = WorldManager.Instance;
            var um = UIManager.Instance;
            if (mv == null || wm == null || um == null) return;

            bool busy = PlayerCommandHandler.Instance != null && PlayerCommandHandler.Instance.GetIsCommandBusy();
            bool traveling = wm.GetCampaignState() == CampaignState.Traveling;
            Camera mapCam = mv.cam != null ? mv.cam : Camera.main;

            var hud = PromptHUD.Instance;
            hud?.HideModeHintBanner();
            // Map nodes have native hover highlight — no yellow focus box needed!
            hud?.HideFocusFrame();
            hud?.BeginInlineBadges();

            if (!busy)
            {
                if (traveling)
                {
                    var restBtn = ReflectionHelpers.GetOnSpotRestButton();
                    if (restBtn != null && restBtn.gameObject.activeInHierarchy)
                    {
                        hud?.PlaceInlineBadgeOnTransform(restBtn.transform, XboxIcon.X, BadgeAnchor.BottomLeft, 0f);
                    }
                }
                else
                {
                    var closeBtn = ReflectionHelpers.GetUIManagerCloseMapButton(um);
                    if (closeBtn != null && closeBtn.gameObject.activeInHierarchy)
                    {
                        hud?.PlaceInlineBadgeOnTransform(closeBtn.transform, XboxIcon.B, BadgeAnchor.BottomLeft, 0f);
                    }
                }
            }

            // Manual pan map smoothly with LT / RT (only when LB modifier is NOT held)
            var scroller = ReflectionHelpers.GetMapScroller(mv);
            if (scroller != null && !busy && !input.LBHeld)
            {
                float relX = ReflectionHelpers.GetScrollNonUIRelX(scroller);
                float pan = 0f;
                if (input.LTHeld) pan -= dt * 0.55f;
                if (input.RTHeld) pan += dt * 0.55f;
                if (!traveling && Mathf.Abs(input.LeftStick.x) > 0.25f) pan += input.LeftStick.x * dt * 0.65f;
                if (Mathf.Abs(pan) > 0.0001f)
                {
                    _needsHeroFrame = false; // User took manual pan control
                    _hasSmoothTarget = false;
                    _relXVelocity = 0f;
                    scroller.SetMapRelX(Mathf.Clamp01(relX + pan));
                }
            }

            if (busy || (MapPlayerTracker.Instance != null && MapPlayerTracker.Instance.isMovingOnMap))
            {
                ClearNodeHover();
                _needsHeroFrame = true;
                _heroFrameElapsed = 0f;
                _hasSmoothTarget = false;
                _relXVelocity = 0f;
                hud?.EndInlineBadges();
                return;
            }

            // Close map if opened as a peek overlay (not traveling) — B closes (LB+View & Long-Press Menu also toggle via GamepadCoordinator)
            if (!traveling && input.BDown)
            {
                Reset();
                hud?.EndInlineBadges();
                um.MapButton();
                return;
            }

            if (traveling && input.XDown)
            {
                Reset();
                hud?.EndInlineBadges();
                wm.TakeOnSpotRest();
                return;
            }

            // Resolve the player's exact current node from MapManager.CurrentMapPath (same source as SetAttainableNodes!)
            MapNode currentNode = GetCurrentMapNode(mv, wm, out int pathCount);

            // Detect whenever player moved to a new node or freshly opened the map
            bool nodeAdvanced = currentNode != _lastCurrentNode || pathCount != _lastPathCount;
            if (nodeAdvanced)
            {
                _lastCurrentNode = currentNode;
                _lastPathCount = pathCount;
                _focusedNode = null;
                _needsHeroFrame = true;
                _heroFrameElapsed = 0f;
            }

            // Collect attainable nodes when traveling
            List<MapNode> candidates = CollectAttainableNodes(mv, traveling);

            if (candidates.Count > 0 && (_focusedNode == null || !candidates.Contains(_focusedNode)))
            {
                // Always default-select the NEXT forward node from currentNode.node.GetNextNodeList()!
                _focusedNode = PickDefaultNextNode(candidates, currentNode);
            }

            // Smoothly frame hero slightly left-of-center (36% viewport X):
            // - If map is still sliding in off-screen (|slideX| > 8), pre-set relX once silently so slide-in lands cleanly on target!
            // - If map is already on screen, glide smoothly with SmoothDamp instead of snapping in 50ms!
            if (_needsHeroFrame && scroller != null)
            {
                _heroFrameElapsed += dt;
                Vector3? heroPos = GetHeroAnchorWorldPos(mv, currentNode)
                    ?? (_focusedNode != null ? (Vector3?)_focusedNode.transform.position : null);
                if (heroPos.HasValue && TryComputeTargetRelX(mv, scroller, mapCam, heroPos.Value, 0.36f, out float targetRelX, out float slideX))
                {
                    if (Mathf.Abs(slideX) > 8f)
                    {
                        // Pre-position silently while map is off-screen so vanilla slide-in eases directly into place!
                        scroller.SetMapRelX(targetRelX);
                        _hasSmoothTarget = false;
                        _relXVelocity = 0f;
                    }
                    else
                    {
                        _smoothTargetRelX = targetRelX;
                        _hasSmoothTarget = true;
                    }
                    _needsHeroFrame = false;
                }
                else if (_heroFrameElapsed > 1.5f)
                {
                    _needsHeroFrame = false;
                }
            }

            // Apply silky-smooth ease-in-out glide whenever moving map while already visible
            if (_hasSmoothTarget && scroller != null)
            {
                float curRelX = ReflectionHelpers.GetScrollNonUIRelX(scroller);
                if (Mathf.Abs(curRelX - _smoothTargetRelX) <= 0.0015f)
                {
                    scroller.SetMapRelX(_smoothTargetRelX);
                    _hasSmoothTarget = false;
                    _relXVelocity = 0f;
                }
                else
                {
                    float nextRelX = Mathf.SmoothDamp(curRelX, _smoothTargetRelX, ref _relXVelocity, 0.22f, 2.8f, dt);
                    scroller.SetMapRelX(Mathf.Clamp01(nextRelX));
                }
            }

            if (candidates.Count == 0)
            {
                ClearNodeHover();
                hud?.EndInlineBadges();
                return;
            }

            if (input.NavPulse != Vector2Int.zero)
            {
                MapNode next = SpatialNavigator.FindNext(candidates, _focusedNode, input.NavPulse, n => SpatialNavigator.WorldToScreen(n.transform.position, mapCam));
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

                    // If newly focused node is near screen edges, glide smoothly so it sits comfortably in view
                    if (scroller != null)
                    {
                        Vector2 nsp = SpatialNavigator.WorldToScreen(_focusedNode.transform.position, mapCam);
                        if ((nsp.x < Screen.width * 0.16f || nsp.x > Screen.width * 0.84f)
                            && TryComputeTargetRelX(mv, scroller, mapCam, _focusedNode.transform.position, 0.50f, out float focusRelX, out _))
                        {
                            _smoothTargetRelX = focusRelX;
                            _hasSmoothTarget = true;
                        }
                    }
                }
            }

            if (_focusedNode != null)
            {
                SetNodeHover(_focusedNode);

                // Crisp [A] badge tightly hugging BottomLeft corner of the focused node (no yellow box!)
                if (_focusedNode.sr != null && _focusedNode.sr.bounds.size.sqrMagnitude > 0.001f)
                {
                    hud?.PlaceInlineBadgeOnWorldBounds(_focusedNode.sr.bounds, XboxIcon.A, BadgeAnchor.BottomLeft, 0f, mapCam);
                }
                else
                {
                    hud?.PlaceInlineBadgeOnTransform(_focusedNode.transform, XboxIcon.A, BadgeAnchor.BottomLeft, 0f);
                }

                if (traveling && (input.ADown || input.YDown))
                {
                    AudioManager.Instance?.PlaySFXOnce("UIButtonClick");
                    GamepadTooltipHelper.ClearOnPageTransition();
                    MapNode chosen = _focusedNode;
                    Reset();
                    hud?.EndInlineBadges();
                    MapPlayerTracker.Instance?.SelectNode(chosen);
                    return;
                }
            }

            hud?.EndInlineBadges();
        }

        private static MapNode GetCurrentMapNode(MapView mv, WorldManager wm, out int pathCount)
        {
            pathCount = 0;
            if (mv != null && mv.mapManager != null && mv.mapManager.CurrentMapPath != null && mv.mapManager.CurrentMapPath.PathByID != null)
            {
                var path = mv.mapManager.CurrentMapPath.PathByID;
                pathCount = path.Count;
                if (pathCount > 0)
                {
                    var node = mv.GetMapNodeByID(path[pathCount - 1]);
                    if (node != null) return node;
                }
            }
            return wm != null ? wm.currentMapNode : null;
        }

        private static Vector3? GetHeroAnchorWorldPos(MapView mv, MapNode currentNode)
        {
            if (currentNode != null) return currentNode.transform.position;
            if (mv != null && mv.hero != null && mv.hero.activeInHierarchy) return mv.hero.transform.position;
            return null;
        }

        private static bool TryComputeTargetRelX(MapView mv, ScrollNonUI scroller, Camera mapCam, Vector3 targetWorldPos, float viewportX, out float targetRelX, out float slideX)
        {
            targetRelX = 0f;
            slideX = 0f;
            if (mv == null || scroller == null || mapCam == null) return false;
            if (!ReflectionHelpers.TryGetScrollNonUILimits(scroller, out float minX, out float maxX)) return false;

            float denom = maxX - minX;
            if (Mathf.Abs(denom) <= 0.0001f) return false;

            GameObject firstParent = ReflectionHelpers.GetMapFirstParent(mv);
            slideX = firstParent != null ? firstParent.transform.localPosition.x : 0f;

            float depthZ = Mathf.Abs(targetWorldPos.z - mapCam.transform.position.z);
            float desiredWorldX = mapCam.ViewportToWorldPoint(new Vector3(viewportX, 0.5f, depthZ)).x;
            float deltaFromScroller = targetWorldPos.x - scroller.transform.position.x;
            float desiredScrollerWorldX = desiredWorldX - deltaFromScroller;

            Transform parent = scroller.transform.parent;
            float parentRestWorldX = parent != null ? (parent.position.x - slideX) : 0f;
            float scaleX = parent != null ? parent.lossyScale.x : 1f;
            if (Mathf.Abs(scaleX) < 0.0001f) scaleX = 1f;

            float desiredLocalX = (desiredScrollerWorldX - parentRestWorldX) / scaleX;
            float oneMinusRelX = (desiredLocalX - minX) / denom;
            targetRelX = Mathf.Clamp01(1f - oneMinusRelX);
            return true;
        }

        private static MapNode PickDefaultNextNode(List<MapNode> candidates, MapNode currentNode)
        {
            if (candidates == null || candidates.Count == 0) return null;

            float refY = currentNode != null ? currentNode.transform.position.y : 0f;

            // Priority 1: Direct forward children from the map graph (currentNode.node.GetNextNodeList())!
            if (currentNode != null && currentNode.node != null)
            {
                var nextNodes = currentNode.node.GetNextNodeList();
                if (nextNodes != null && nextNodes.Count > 0)
                {
                    var validNext = nextNodes.Where(n => n != null && candidates.Contains(n)).ToList();
                    if (validNext.Count > 0)
                    {
                        var unvisitedNext = validNext
                            .Where(n => !n.visited)
                            .OrderBy(n => Mathf.Abs(n.transform.position.y - refY))
                            .ThenBy(n => n.transform.position.x)
                            .FirstOrDefault();
                        if (unvisitedNext != null) return unvisitedNext;

                        return validNext
                            .OrderBy(n => Mathf.Abs(n.transform.position.y - refY))
                            .ThenBy(n => n.transform.position.x)
                            .First();
                    }
                }

                // Priority 2: Strictly deeper map depth than currentNode
                int curDepth = currentNode.node.depth;
                var deeper = candidates
                    .Where(n => n.node != null && n.node.depth > curDepth)
                    .OrderBy(n => n.visited ? 1 : 0)
                    .ThenBy(n => Mathf.Abs(n.transform.position.y - refY))
                    .FirstOrDefault();
                if (deeper != null) return deeper;
            }

            // Priority 3: Any unvisited attainable node
            var anyUnvisited = candidates
                .Where(n => !n.visited)
                .OrderByDescending(n => n.transform.position.x)
                .ThenBy(n => Mathf.Abs(n.transform.position.y - refY))
                .FirstOrDefault();
            if (anyUnvisited != null) return anyUnvisited;

            // Priority 4: Rightmost candidate instead of leftmost previous node
            return candidates[candidates.Count - 1];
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
