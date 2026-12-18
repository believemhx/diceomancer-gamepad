using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceomancerGamepad.Navigation
{
    /// <summary>
    /// Generic 2D directional nearest-neighbor selector for screen-space points.
    /// Used for RNumbers, Store shelves, Map nodes, and UGUI button grids.
    /// </summary>
    public static class SpatialNavigator
    {
        public static T FindNext<T>(IList<T> items, T current, Vector2Int dir, Func<T, Vector2> getScreenPos) where T : class
        {
            if (items == null || items.Count == 0) return null;
            if (current == null || !items.Contains(current))
            {
                return FindClosestToCenter(items, getScreenPos);
            }
            if (items.Count == 1) return current;

            Vector2 origin = getScreenPos(current);
            Vector2 d = new Vector2(dir.x, dir.y).normalized;
            float resScale = Mathf.Max(0.75f, Screen.height / 1080f);
            float minAlong = 6f * resScale;
            float minWrapBack = -20f * resScale;

            T best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < items.Count; i++)
            {
                T cand = items[i];
                if (cand == null || ReferenceEquals(cand, current)) continue;

                Vector2 delta = getScreenPos(cand) - origin;
                float along = Vector2.Dot(delta, d);
                if (along <= minAlong) continue; // Must be strictly in the pressed direction

                float perp = Mathf.Abs(delta.x * d.y - delta.y * d.x);
                // Prefer targets closely aligned with the movement axis
                float score = along + perp * 2.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = cand;
                }
            }

            if (best != null) return best;

            // Soft wrap-around when pressing at the extreme edge (feels great for lists/rows)
            T wrapBest = null;
            float wrapScore = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                T cand = items[i];
                if (cand == null || ReferenceEquals(cand, current)) continue;

                Vector2 delta = getScreenPos(cand) - origin;
                float along = Vector2.Dot(delta, d);
                float perp = Mathf.Abs(delta.x * d.y - delta.y * d.x);
                // Prefer the farthest back along the same line
                if (along < minWrapBack)
                {
                    float score = along + perp * 3.5f;
                    if (score < wrapScore)
                    {
                        wrapScore = score;
                        wrapBest = cand;
                    }
                }
            }

            return wrapBest ?? current;
        }

        public static T FindClosestToCenter<T>(IList<T> items, Func<T, Vector2> getScreenPos) where T : class
        {
            if (items == null || items.Count == 0) return null;
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            T best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                if (item == null) continue;
                float dist = Vector2.SqrMagnitude(getScreenPos(item) - center);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = item;
                }
            }
            return best;
        }

        public static Vector2 WorldToScreen(Vector3 worldPos, Camera cam = null)
        {
            Camera c = cam != null ? cam : Camera.main;
            if (c == null) return Vector2.zero;
            Vector3 sp = c.WorldToScreenPoint(worldPos);
            return new Vector2(sp.x, sp.y);
        }
    }
}
