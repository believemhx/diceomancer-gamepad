using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiceomancerGamepad.Core
{
    /// <summary>
    /// Unified Xbox controller polling:
    /// 1. Primary: Unity InputSystem (Gamepad.current / Gamepad.all)
    /// 2. Automatic Fallback: Native Windows XInput (xinput1_4.dll / xinput1_3.dll)
    ///    so wired/wireless/Bluetooth Xbox controllers work reliably even if Unity InputSystem misses them.
    /// </summary>
    public class XboxInputState
    {
        public bool Connected { get; private set; }
        public string ConnectedDeviceName { get; private set; } = "";
        public bool AnyActivityThisFrame { get; private set; }

        public bool ADown { get; private set; }
        public bool AHeld { get; private set; }
        public bool AUp { get; private set; }

        public bool BDown { get; private set; }
        public bool BHeld { get; private set; }

        public bool XDown { get; private set; }
        public bool XHeld { get; private set; }

        public bool YDown { get; private set; }
        public bool YHeld { get; private set; }

        public bool LBDown { get; private set; }
        public bool LBHeld { get; private set; }
        public bool LBTap { get; private set; }

        public bool RBDown { get; private set; }
        public bool RBHeld { get; private set; }
        public bool RBTap { get; private set; }

        public bool LTDown { get; private set; }
        public bool LTHeld { get; private set; }
        public bool LTUp { get; private set; }

        public bool RTDown { get; private set; }
        public bool RTHeld { get; private set; }
        public bool RTUp { get; private set; }

        public bool MenuDown { get; private set; }
        public bool MenuHeld { get; private set; }
        public bool MenuTap { get; private set; }
        public float MenuHoldTime { get; private set; }

        public bool ViewDown { get; private set; }
        public bool ViewHeld { get; private set; }
        public bool ViewTap { get; private set; }
        public float ViewHoldTime { get; private set; }

        public bool LSDown { get; private set; }
        public bool RSDown { get; private set; }

        public Vector2 LeftStick { get; private set; }
        public Vector2 RightStick { get; private set; }
        public Vector2 DPad { get; private set; }
        public Vector2Int NavPulse { get; private set; }

        private bool _prevA, _prevB, _prevX, _prevY;
        private bool _prevLB, _prevRB, _prevLT, _prevRT;
        private bool _prevMenu, _prevView, _prevLS, _prevRS;

        private Vector2Int _lastHeldDir = Vector2Int.zero;
        private float _dirHoldTimer;
        private bool _dirRepeating;
        private float _lbHoldTime;
        private float _rbHoldTime;
        private float _menuHoldTime;
        private float _viewHoldTime;
        private bool _lbUsedInChord;
        private bool _rbUsedInChord;
        private bool _menuUsedInChord;
        private bool _viewUsedInChord;
        private bool _menuHoldConsumed;
        private bool _viewHoldConsumed;
        private int _activeXInputSlot = -1;

        public void ConsumeRBTap() => _rbUsedInChord = true;
        public void ConsumeMenuHold() => _menuHoldConsumed = true;
        public void ConsumeViewHold() => _viewHoldConsumed = true;
        public bool IsMenuHoldConsumed => _menuHoldConsumed;
        public bool IsViewHoldConsumed => _viewHoldConsumed;
        private float _xinputScanTimer;
        private bool _xinputUnavailable;

        #region Native Windows XInput Interop
        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        private const ushort XINPUT_DPAD_UP = 0x0001;
        private const ushort XINPUT_DPAD_DOWN = 0x0002;
        private const ushort XINPUT_DPAD_LEFT = 0x0004;
        private const ushort XINPUT_DPAD_RIGHT = 0x0008;
        private const ushort XINPUT_START = 0x0010;
        private const ushort XINPUT_BACK = 0x0020;
        private const ushort XINPUT_LEFT_THUMB = 0x0040;
        private const ushort XINPUT_RIGHT_THUMB = 0x0080;
        private const ushort XINPUT_LEFT_SHOULDER = 0x0100;
        private const ushort XINPUT_RIGHT_SHOULDER = 0x0200;
        private const ushort XINPUT_A = 0x1000;
        private const ushort XINPUT_B = 0x2000;
        private const ushort XINPUT_X = 0x4000;
        private const ushort XINPUT_Y = 0x8000;

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState14(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState13(uint dwUserIndex, out XINPUT_STATE pState);

        private bool _useXInput13;

        private bool TryReadXInput(out XINPUT_STATE state, out int slotIndex, float dt)
        {
            state = default;
            slotIndex = -1;
            if (_xinputUnavailable) return false;

            try
            {
                // Fast path: check previously active slot first
                if (_activeXInputSlot >= 0)
                {
                    if (CallXInput((uint)_activeXInputSlot, out state) == 0)
                    {
                        slotIndex = _activeXInputSlot;
                        return true;
                    }
                    _activeXInputSlot = -1;
                }

                // Scan slots 0..3 at most every 0.5s when disconnected to keep overhead zero
                _xinputScanTimer -= dt;
                if (_xinputScanTimer > 0f) return false;
                _xinputScanTimer = 0.5f;

                for (uint i = 0; i < 4; i++)
                {
                    if (CallXInput(i, out state) == 0)
                    {
                        _activeXInputSlot = (int)i;
                        slotIndex = _activeXInputSlot;
                        return true;
                    }
                }
            }
            catch (DllNotFoundException)
            {
                if (!_useXInput13)
                {
                    _useXInput13 = true;
                }
                else
                {
                    _xinputUnavailable = true;
                }
            }
            catch
            {
                _xinputUnavailable = true;
            }
            return false;
        }

        private uint CallXInput(uint index, out XINPUT_STATE state)
        {
            return _useXInput13 ? XInputGetState13(index, out state) : XInputGetState14(index, out state);
        }
        #endregion

        public void Poll(float unscaledDt)
        {
            ClearEdges();

            if (!ModConfig.EnableGamepad.Value || !Application.isFocused)
            {
                Connected = false;
                ConnectedDeviceName = "";
                ResetHolds();
                return;
            }

            bool a, b, x, y, lb, rb, lt, rt, menu, view, ls, rs;
            Vector2 rawLS, rawRS, dpad;

            Gamepad gp = Gamepad.current;
            if (gp == null && Gamepad.all.Count > 0)
            {
                gp = Gamepad.all[0];
            }

            if (gp != null)
            {
                Connected = true;
                ConnectedDeviceName = gp.displayName;
                a = gp.buttonSouth.isPressed;
                b = gp.buttonEast.isPressed;
                x = gp.buttonWest.isPressed;
                y = gp.buttonNorth.isPressed;
                lb = gp.leftShoulder.isPressed;
                rb = gp.rightShoulder.isPressed;
                lt = gp.leftTrigger.ReadValue() > 0.45f;
                rt = gp.rightTrigger.ReadValue() > 0.45f;
                menu = gp.startButton.isPressed;
                view = gp.selectButton.isPressed;
                ls = gp.leftStickButton.isPressed;
                rs = gp.rightStickButton.isPressed;
                rawLS = gp.leftStick.ReadValue();
                rawRS = gp.rightStick.ReadValue();
                dpad = gp.dpad.ReadValue();
            }
            else if (TryReadXInput(out XINPUT_STATE xi, out int slot, unscaledDt))
            {
                Connected = true;
                ConnectedDeviceName = $"Xbox Controller (XInput #{slot + 1})";
                ushort btns = xi.Gamepad.wButtons;
                a = (btns & XINPUT_A) != 0;
                b = (btns & XINPUT_B) != 0;
                x = (btns & XINPUT_X) != 0;
                y = (btns & XINPUT_Y) != 0;
                lb = (btns & XINPUT_LEFT_SHOULDER) != 0;
                rb = (btns & XINPUT_RIGHT_SHOULDER) != 0;
                lt = xi.Gamepad.bLeftTrigger > 115;
                rt = xi.Gamepad.bRightTrigger > 115;
                menu = (btns & XINPUT_START) != 0;
                view = (btns & XINPUT_BACK) != 0;
                ls = (btns & XINPUT_LEFT_THUMB) != 0;
                rs = (btns & XINPUT_RIGHT_THUMB) != 0;
                rawLS = new Vector2(NormalizeThumb(xi.Gamepad.sThumbLX), NormalizeThumb(xi.Gamepad.sThumbLY));
                rawRS = new Vector2(NormalizeThumb(xi.Gamepad.sThumbRX), NormalizeThumb(xi.Gamepad.sThumbRY));
                float dx = ((btns & XINPUT_DPAD_RIGHT) != 0 ? 1f : 0f) - ((btns & XINPUT_DPAD_LEFT) != 0 ? 1f : 0f);
                float dy = ((btns & XINPUT_DPAD_UP) != 0 ? 1f : 0f) - ((btns & XINPUT_DPAD_DOWN) != 0 ? 1f : 0f);
                dpad = new Vector2(dx, dy);
            }
            else
            {
                Connected = false;
                ConnectedDeviceName = "";
                ResetHolds();
                return;
            }

            float dz = Mathf.Clamp(ModConfig.StickDeadzone.Value, 0.1f, 0.7f);

            ADown = a && !_prevA; AHeld = a; AUp = !a && _prevA;
            BDown = b && !_prevB; BHeld = b;
            XDown = x && !_prevX; XHeld = x;
            YDown = y && !_prevY; YHeld = y;
            LBDown = lb && !_prevLB; LBHeld = lb;
            RBDown = rb && !_prevRB; RBHeld = rb;

            // Track LB/RB chord usage so holding any LB+Button combo never triggers an accidental single tap
            if (lb && (a || b || x || y || rb || lt || menu || view)) _lbUsedInChord = true;
            if (rb && lb) _rbUsedInChord = true;

            if (lb)
            {
                _lbHoldTime += unscaledDt;
            }
            else
            {
                if (_prevLB && !_lbUsedInChord && _lbHoldTime < 0.35f) LBTap = true;
                _lbHoldTime = 0f;
                _lbUsedInChord = false;
            }

            if (rb)
            {
                _rbHoldTime += unscaledDt;
            }
            else
            {
                if (_prevRB && !_rbUsedInChord && _rbHoldTime < 0.35f) RBTap = true;
                _rbHoldTime = 0f;
                _rbUsedInChord = false;
            }
            LTDown = lt && !_prevLT; LTHeld = lt; LTUp = !lt && _prevLT;
            RTDown = rt && !_prevRT; RTHeld = rt; RTUp = !rt && _prevRT;
            MenuDown = menu && !_prevMenu; MenuHeld = menu;
            ViewDown = view && !_prevView; ViewHeld = view;

            // Track Menu / View tap vs hold (and suppress tap when used in LB chord or after hold action fires)
            if (menu && lb) _menuUsedInChord = true;
            if (view && lb) _viewUsedInChord = true;

            if (menu)
            {
                _menuHoldTime += unscaledDt;
                MenuHoldTime = _menuHoldTime;
            }
            else
            {
                if (_prevMenu && !_menuUsedInChord && !_menuHoldConsumed && _menuHoldTime < 0.38f)
                    MenuTap = true;
                _menuHoldTime = 0f;
                MenuHoldTime = 0f;
                _menuUsedInChord = false;
                _menuHoldConsumed = false;
            }

            if (view)
            {
                _viewHoldTime += unscaledDt;
                ViewHoldTime = _viewHoldTime;
            }
            else
            {
                if (_prevView && !_viewUsedInChord && !_viewHoldConsumed && _viewHoldTime < 0.38f)
                    ViewTap = true;
                _viewHoldTime = 0f;
                ViewHoldTime = 0f;
                _viewUsedInChord = false;
                _viewHoldConsumed = false;
            }

            LSDown = ls && !_prevLS;
            RSDown = rs && !_prevRS;

            _prevA = a; _prevB = b; _prevX = x; _prevY = y;
            _prevLB = lb; _prevRB = rb; _prevLT = lt; _prevRT = rt;
            _prevMenu = menu; _prevView = view; _prevLS = ls; _prevRS = rs;

            LeftStick = rawLS.magnitude >= dz ? rawLS : Vector2.zero;
            RightStick = rawRS.magnitude >= dz ? rawRS : Vector2.zero;
            DPad = dpad;

            Vector2Int dir = Vector2Int.zero;
            if (Mathf.Abs(DPad.x) > 0.5f || Mathf.Abs(DPad.y) > 0.5f)
            {
                if (Mathf.Abs(DPad.x) >= Mathf.Abs(DPad.y))
                    dir = new Vector2Int(DPad.x > 0 ? 1 : -1, 0);
                else
                    dir = new Vector2Int(0, DPad.y > 0 ? 1 : -1);
            }
            else if (LeftStick.magnitude >= Mathf.Max(dz, 0.45f))
            {
                if (Mathf.Abs(LeftStick.x) >= Mathf.Abs(LeftStick.y))
                    dir = new Vector2Int(LeftStick.x > 0 ? 1 : -1, 0);
                else
                    dir = new Vector2Int(0, LeftStick.y > 0 ? 1 : -1);
            }

            if (dir == Vector2Int.zero)
            {
                _lastHeldDir = Vector2Int.zero;
                _dirHoldTimer = 0f;
                _dirRepeating = false;
            }
            else if (dir != _lastHeldDir)
            {
                NavPulse = dir;
                _lastHeldDir = dir;
                _dirHoldTimer = 0f;
                _dirRepeating = false;
            }
            else
            {
                _dirHoldTimer += unscaledDt;
                float threshold = _dirRepeating
                    ? Mathf.Max(0.05f, ModConfig.RepeatInterval.Value)
                    : Mathf.Max(0.12f, ModConfig.RepeatInitialDelay.Value);
                if (_dirHoldTimer >= threshold)
                {
                    NavPulse = dir;
                    _dirHoldTimer = 0f;
                    _dirRepeating = true;
                }
            }

            AnyActivityThisFrame =
                ADown || BDown || XDown || YDown ||
                AHeld || BHeld || XHeld || YHeld || LBHeld || RBHeld || LTHeld || RTHeld || MenuHeld || ViewHeld ||
                LBDown || RBDown || LTDown || RTDown ||
                MenuDown || MenuTap || ViewDown || ViewTap || LSDown || RSDown ||
                NavPulse != Vector2Int.zero ||
                LeftStick != Vector2.zero || RightStick != Vector2.zero || DPad != Vector2.zero;
        }

        private static float NormalizeThumb(short value)
        {
            return Mathf.Clamp(value / 32767f, -1f, 1f);
        }

        private void ClearEdges()
        {
            ADown = AUp = BDown = XDown = YDown = false;
            LBDown = LBTap = RBDown = RBTap = LTDown = LTUp = RTDown = RTUp = false;
            MenuDown = MenuTap = ViewDown = ViewTap = LSDown = RSDown = false;
            NavPulse = Vector2Int.zero;
            AnyActivityThisFrame = false;
        }

        private void ResetHolds()
        {
            AHeld = BHeld = XHeld = YHeld = false;
            LBHeld = RBHeld = LTHeld = RTHeld = MenuHeld = ViewHeld = false;
            LeftStick = RightStick = DPad = Vector2.zero;
            _prevA = _prevB = _prevX = _prevY = false;
            _prevLB = _prevRB = _prevLT = _prevRT = false;
            _prevMenu = _prevView = _prevLS = _prevRS = false;
            _lastHeldDir = Vector2Int.zero;
            _dirHoldTimer = 0f;
            _dirRepeating = false;
            _lbHoldTime = 0f;
            _rbHoldTime = 0f;
            _menuHoldTime = 0f;
            _viewHoldTime = 0f;
            MenuHoldTime = 0f;
            ViewHoldTime = 0f;
            _lbUsedInChord = false;
            _rbUsedInChord = false;
            _menuUsedInChord = false;
            _viewUsedInChord = false;
            _menuHoldConsumed = false;
            _viewHoldConsumed = false;
        }
    }
}
