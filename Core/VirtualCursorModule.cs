using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DiceomancerGamepad.Core
{
    /// <summary>
    /// Controls the Windows hardware cursor smoothly for Right-Stick virtual cursor mode,
    /// drag-and-drop interactions, and fallback clicking on any UI/mini-game element.
    /// </summary>
    public class VirtualCursorModule : MonoBehaviour
    {
        public static VirtualCursorModule Instance { get; private set; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, int dwData, UIntPtr dwExtraInfo);

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;

        public bool IsVirtualCursorActive { get; private set; }
        public Vector2 CurrentScreenPos { get; private set; }

        private Vector2 _subPixelAccum;
        private bool _isLeftButtonHeldByCursor;
        private bool _isRightButtonHeldByCursor;
        private float _lastSyntheticMoveTime;

        public bool WasMovedSyntheticallyRecently => Time.unscaledTime - _lastSyntheticMoveTime < 0.12f;

        private void Awake()
        {
            Instance = this;
        }

        public void SetVirtualCursorActive(bool active)
        {
            if (IsVirtualCursorActive == active) return;
            IsVirtualCursorActive = active;
            if (!active)
            {
                ReleaseHeldButtons();
            }
            else
            {
                CurrentScreenPos = Input.mousePosition;
            }
        }

        public void MoveByStick(Vector2 stick, float unscaledDt)
        {
            if (!Application.isFocused || stick == Vector2.zero) return;

            if (!IsVirtualCursorActive)
            {
                SetVirtualCursorActive(true);
            }

            // Non-linear response curve + resolution-independent scaling (snappy on 1080p, 2K, and 4K!)
            float mag = Mathf.Clamp01(stick.magnitude);
            float curved = Mathf.Lerp(0.28f, 1.0f, mag * mag);
            float dpiScale = Mathf.Max(0.75f, Screen.height / 1080f);
            float speed = ModConfig.VirtualCursorSpeed.Value * curved * dpiScale;

            Vector2 delta = stick.normalized * (speed * unscaledDt);
            // Screen Y in Win32 goes downward, Unity Y goes upward
            _subPixelAccum.x += delta.x;
            _subPixelAccum.y -= delta.y;

            int dx = Mathf.RoundToInt(_subPixelAccum.x);
            int dy = Mathf.RoundToInt(_subPixelAccum.y);
            if (dx == 0 && dy == 0) return;

            _subPixelAccum.x -= dx;
            _subPixelAccum.y -= dy;

            if (GetCursorPos(out POINT pt))
            {
                int nx = pt.X + dx;
                int ny = pt.Y + dy;
                ClampToGameClientRect(ref nx, ref ny);
                _lastSyntheticMoveTime = Time.unscaledTime;
                SetCursorPos(nx, ny);
                CurrentScreenPos = new Vector2(
                    Mathf.Clamp(Input.mousePosition.x + dx, 0, Screen.width),
                    Mathf.Clamp(Input.mousePosition.y - dy, 0, Screen.height));
            }
        }

        public void CenterCursor()
        {
            WarpToUnityScreenPosition(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        }

        public void WarpToUnityScreenPosition(Vector2 unityScreenPos)
        {
            if (!Application.isFocused) return;
            IntPtr hwnd = GetActiveWindow();
            if (hwnd == IntPtr.Zero) return;

            int clientX = Mathf.Clamp(Mathf.RoundToInt(unityScreenPos.x), 2, Mathf.Max(2, Screen.width - 2));
            int clientY = Mathf.Clamp(Mathf.RoundToInt(Screen.height - unityScreenPos.y), 2, Mathf.Max(2, Screen.height - 2));
            POINT pt = new POINT { X = clientX, Y = clientY };
            if (ClientToScreen(hwnd, ref pt))
            {
                _lastSyntheticMoveTime = Time.unscaledTime;
                SetCursorPos(pt.X, pt.Y);
                CurrentScreenPos = unityScreenPos;
            }
        }

        public void SetLeftButton(bool down)
        {
            if (!Application.isFocused) return;
            if (down && !_isLeftButtonHeldByCursor)
            {
                _isLeftButtonHeldByCursor = true;
                _lastSyntheticMoveTime = Time.unscaledTime;
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            }
            else if (!down && _isLeftButtonHeldByCursor)
            {
                _isLeftButtonHeldByCursor = false;
                _lastSyntheticMoveTime = Time.unscaledTime;
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
        }

        public void SetRightButton(bool down)
        {
            if (!Application.isFocused) return;
            if (down && !_isRightButtonHeldByCursor)
            {
                _isRightButtonHeldByCursor = true;
                _lastSyntheticMoveTime = Time.unscaledTime;
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
            }
            else if (!down && _isRightButtonHeldByCursor)
            {
                _isRightButtonHeldByCursor = false;
                _lastSyntheticMoveTime = Time.unscaledTime;
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            }
        }

        public void SendWheel(int delta)
        {
            if (!Application.isFocused || delta == 0) return;
            _lastSyntheticMoveTime = Time.unscaledTime;
            mouse_event(MOUSEEVENTF_WHEEL, 0, 0, delta, UIntPtr.Zero);
        }

        public void ReleaseHeldButtons()
        {
            if (_isLeftButtonHeldByCursor)
            {
                _isLeftButtonHeldByCursor = false;
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
            if (_isRightButtonHeldByCursor)
            {
                _isRightButtonHeldByCursor = false;
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            }
        }

        private void ClampToGameClientRect(ref int screenX, ref int screenY)
        {
            IntPtr hwnd = GetActiveWindow();
            if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out RECT rect)) return;

            POINT topLeft = new POINT { X = rect.Left, Y = rect.Top };
            POINT bottomRight = new POINT { X = rect.Right, Y = rect.Bottom };
            if (!ClientToScreen(hwnd, ref topLeft) || !ClientToScreen(hwnd, ref bottomRight)) return;

            screenX = Mathf.Clamp(screenX, topLeft.X + 2, Mathf.Max(topLeft.X + 2, bottomRight.X - 2));
            screenY = Mathf.Clamp(screenY, topLeft.Y + 2, Mathf.Max(topLeft.Y + 2, bottomRight.Y - 2));
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                ReleaseHeldButtons();
            }
        }

        private void OnDestroy()
        {
            ReleaseHeldButtons();
        }
    }
}
