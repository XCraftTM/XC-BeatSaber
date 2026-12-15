#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using XC.Gamepad.Math;

namespace XC.Gamepad.Input
{
    /// <summary>
    /// Native Windows 8/10/11 multi-touch reader for XC.Gamepad.
    /// Subclasses Beat Saber's Win32 window to intercept <c>WM_POINTERDOWN</c>/<c>WM_POINTERUPDATE</c>/<c>WM_POINTERUP</c>
    /// for true simultaneous multi-finger tracking (zero external native DLLs), with automatic fallback to
    /// <see cref="Touchscreen.current"/> when Unity's InputSystem provides touches directly.
    /// </summary>
    internal sealed class Win32TouchInput : IDisposable
    {
        private const int GWLP_WNDPROC = -4;
        private const int SM_MAXIMUMTOUCHES = 95;
        private const uint WM_POINTERUPDATE = 0x0245;
        private const uint WM_POINTERDOWN = 0x0246;
        private const uint WM_POINTERUP = 0x0247;
        private const uint WM_POINTERCAPTURECHANGED = 0x024C;
        private const int PT_TOUCH = 2;

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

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

        private sealed class TrackedPointer
        {
            public uint Id;
            public float U;
            public float V;
            public float StartU;
            public float StartV;
            public float PrevU;
            public float PrevV;
            public bool BeganPending;
            public bool EndedPending;
            public bool IsDown;
        }

        private readonly object _lock = new object();
        private readonly Dictionary<uint, TrackedPointer> _win32Pointers = new Dictionary<uint, TrackedPointer>();
        private readonly Dictionary<int, TrackedPointer> _unityPointers = new Dictionary<int, TrackedPointer>();
        private readonly List<TouchContact> _frameContacts = new List<TouchContact>(10);

        private IntPtr _hwnd;
        private IntPtr _origWndProc;
        private WndProcDelegate? _wndProcDelegate;
        private bool _hookAttempted;
        private float _nextHookRetryTime;
        private bool _disposed;
        private bool _receivedWin32Pointer;
        private int _maxHardwareTouches = -1;

        /// <summary>Maximum simultaneous touch contacts reported by Windows (0 if no touchscreen hardware is present).</summary>
        public int MaxTouchContacts
        {
            get
            {
                if (_maxHardwareTouches < 0)
                {
                    _maxHardwareTouches = QueryMaxTouchContacts();
                }

                return _maxHardwareTouches;
            }
        }

        /// <summary>True if Windows reports touchscreen hardware or Unity exposes a <see cref="Touchscreen"/> device.</summary>
        public bool IsTouchscreenPresent => MaxTouchContacts > 0 || Touchscreen.current != null;

        /// <summary>True when our Win32 <c>WM_POINTER</c> hook is currently attached to Beat Saber's window.</summary>
        public bool IsWindowHooked => _hwnd != IntPtr.Zero && _origWndProc != IntPtr.Zero;

        /// <summary>
        /// Polls all currently active (and just-ended) touch contacts in normalized Unity screen coordinates
        /// (<c>U: 0=left..1=right</c>, <c>V: 0=bottom..1=top</c>).
        /// </summary>
        public IReadOnlyList<TouchContact> Poll(bool enableTouch)
        {
            _frameContacts.Clear();
            if (_disposed || !enableTouch)
            {
                return _frameContacts;
            }

            if (Application.platform == RuntimePlatform.WindowsPlayer && !IsWindowHooked)
            {
                float now = Time.unscaledTime;
                if (!_hookAttempted || now >= _nextHookRetryTime)
                {
                    _hookAttempted = true;
                    _nextHookRetryTime = now + 2f;
                    TryHookGameWindow();
                }
            }

            // 1. Drain native Win32 WM_POINTER contacts (preferred on Windows Standalone for true 10-finger support).
            lock (_lock)
            {
                if (_win32Pointers.Count > 0)
                {
                    List<uint>? toRemove = null;
                    foreach (TrackedPointer p in _win32Pointers.Values)
                    {
                        float du = p.U - p.PrevU;
                        float dv = p.V - p.PrevV;
                        _frameContacts.Add(new TouchContact(
                            id: unchecked((int)p.Id),
                            u: p.U,
                            v: p.V,
                            startU: p.StartU,
                            startV: p.StartV,
                            deltaU: du,
                            deltaV: dv,
                            beganThisFrame: p.BeganPending,
                            endedThisFrame: p.EndedPending));

                        p.PrevU = p.U;
                        p.PrevV = p.V;
                        p.BeganPending = false;
                        if (p.EndedPending || !p.IsDown)
                        {
                            toRemove ??= new List<uint>(2);
                            toRemove.Add(p.Id);
                        }
                    }

                    if (toRemove != null)
                    {
                        for (int i = 0; i < toRemove.Count; i++)
                        {
                            _win32Pointers.Remove(toRemove[i]);
                        }
                    }
                }
            }

            // 2. Fallback to Unity InputSystem Touchscreen if Win32 WM_POINTER hasn't fired (e.g. non-Win32 or InputSystem-routed touch).
            if (_frameContacts.Count == 0 && !_receivedWin32Pointer)
            {
                PollUnityInputSystemTouches();
            }

            return _frameContacts;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            UnhookGameWindow();
            lock (_lock)
            {
                _win32Pointers.Clear();
            }

            _unityPointers.Clear();
        }

        private void PollUnityInputSystemTouches()
        {
            Touchscreen? ts = Touchscreen.current;
            if (ts == null)
            {
                _unityPointers.Clear();
                return;
            }

            float w = Mathf.Max(1f, Screen.width);
            float h = Mathf.Max(1f, Screen.height);
            HashSet<int>? seenIds = null;

            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl touch = touches[i];
                bool pressed = touch.press.isPressed;
                bool began = touch.press.wasPressedThisFrame;
                bool ended = touch.press.wasReleasedThisFrame;
                if (!pressed && !began && !ended)
                {
                    continue;
                }

                int id = touch.touchId.ReadValue();
                if (id == 0)
                {
                    id = i + 1;
                }

                Vector2 px = touch.position.ReadValue();
                float u = GamepadMath.Clamp(px.x / w, 0f, 1f);
                float v = GamepadMath.Clamp(px.y / h, 0f, 1f);

                seenIds ??= new HashSet<int>();
                seenIds.Add(id);

                if (!_unityPointers.TryGetValue(id, out TrackedPointer? tracked) || began)
                {
                    tracked = new TrackedPointer
                    {
                        Id = unchecked((uint)id),
                        U = u,
                        V = v,
                        StartU = u,
                        StartV = v,
                        PrevU = u,
                        PrevV = v,
                        IsDown = pressed,
                    };
                    _unityPointers[id] = tracked;
                }

                float du = u - tracked.PrevU;
                float dv = v - tracked.PrevV;
                tracked.U = u;
                tracked.V = v;
                tracked.PrevU = u;
                tracked.PrevV = v;

                _frameContacts.Add(new TouchContact(
                    id: id,
                    u: u,
                    v: v,
                    startU: tracked.StartU,
                    startV: tracked.StartV,
                    deltaU: du,
                    deltaV: dv,
                    beganThisFrame: began,
                    endedThisFrame: ended || !pressed));

                if (ended || !pressed)
                {
                    _unityPointers.Remove(id);
                }
            }

            if (_unityPointers.Count > 0)
            {
                List<int>? stale = null;
                foreach (int id in _unityPointers.Keys)
                {
                    if (seenIds == null || !seenIds.Contains(id))
                    {
                        stale ??= new List<int>(2);
                        stale.Add(id);
                    }
                }

                if (stale != null)
                {
                    for (int i = 0; i < stale.Count; i++)
                    {
                        _unityPointers.Remove(stale[i]);
                    }
                }
            }
        }

        private void TryHookGameWindow()
        {
            try
            {
                IntPtr hwnd = FindOwnUnityWindow();
                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                _wndProcDelegate = WindowProc;
                IntPtr newProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
                IntPtr prev = SetWindowLongPtr(hwnd, GWLP_WNDPROC, newProc);
                if (prev == IntPtr.Zero)
                {
                    _wndProcDelegate = null;
                    return;
                }

                _hwnd = hwnd;
                _origWndProc = prev;
            }
            catch
            {
                _hwnd = IntPtr.Zero;
                _origWndProc = IntPtr.Zero;
                _wndProcDelegate = null;
            }
        }

        private void UnhookGameWindow()
        {
            try
            {
                if (_hwnd != IntPtr.Zero && _origWndProc != IntPtr.Zero)
                {
                    SetWindowLongPtr(_hwnd, GWLP_WNDPROC, _origWndProc);
                }
            }
            catch
            {
                // Window may already be destroyed on shutdown.
            }
            finally
            {
                _hwnd = IntPtr.Zero;
                _origWndProc = IntPtr.Zero;
                _wndProcDelegate = null;
            }
        }

        private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (!_disposed && (msg == WM_POINTERDOWN || msg == WM_POINTERUPDATE || msg == WM_POINTERUP || msg == WM_POINTERCAPTURECHANGED))
            {
                HandleWin32PointerMessage(hWnd, msg, wParam, lParam);
            }

            return _origWndProc != IntPtr.Zero
                ? CallWindowProcW(_origWndProc, hWnd, msg, wParam, lParam)
                : DefWindowProcW(hWnd, msg, wParam, lParam);
        }

        private void HandleWin32PointerMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                uint pointerId = (uint)(wParam.ToInt64() & 0xFFFF);
                if (pointerId == 0)
                {
                    return;
                }

                if (!GetPointerType(pointerId, out int ptrType) || ptrType != PT_TOUCH)
                {
                    return;
                }

                _receivedWin32Pointer = true;

                long lp = lParam.ToInt64();
                var pt = new POINT
                {
                    X = (short)(lp & 0xFFFF),
                    Y = (short)((lp >> 16) & 0xFFFF),
                };

                if (!ScreenToClient(hWnd, ref pt) || !GetClientRect(hWnd, out RECT rect))
                {
                    return;
                }

                int width = System.Math.Max(1, rect.Right - rect.Left);
                int height = System.Math.Max(1, rect.Bottom - rect.Top);
                float u = GamepadMath.Clamp(pt.X / (float)width, 0f, 1f);
                float v = GamepadMath.Clamp(1f - (pt.Y / (float)height), 0f, 1f);

                lock (_lock)
                {
                    if (msg == WM_POINTERDOWN)
                    {
                        _win32Pointers[pointerId] = new TrackedPointer
                        {
                            Id = pointerId,
                            U = u,
                            V = v,
                            StartU = u,
                            StartV = v,
                            PrevU = u,
                            PrevV = v,
                            BeganPending = true,
                            EndedPending = false,
                            IsDown = true,
                        };
                    }
                    else if (msg == WM_POINTERUPDATE)
                    {
                        if (_win32Pointers.TryGetValue(pointerId, out TrackedPointer? existing))
                        {
                            existing.U = u;
                            existing.V = v;
                            existing.IsDown = true;
                        }
                        else
                        {
                            _win32Pointers[pointerId] = new TrackedPointer
                            {
                                Id = pointerId,
                                U = u,
                                V = v,
                                StartU = u,
                                StartV = v,
                                PrevU = u,
                                PrevV = v,
                                BeganPending = true,
                                EndedPending = false,
                                IsDown = true,
                            };
                        }
                    }
                    else if (msg == WM_POINTERUP || msg == WM_POINTERCAPTURECHANGED)
                    {
                        if (_win32Pointers.TryGetValue(pointerId, out TrackedPointer? existing))
                        {
                            existing.U = u;
                            existing.V = v;
                            existing.IsDown = false;
                            existing.EndedPending = true;
                        }
                    }
                }
            }
            catch
            {
                // Never throw across native Win32 WndProc boundaries.
            }
        }

        private static IntPtr FindOwnUnityWindow()
        {
            uint myPid = GetCurrentProcessId();
            IntPtr active = GetActiveWindow();
            if (active != IntPtr.Zero && IsOwnVisibleWindow(active, myPid))
            {
                return active;
            }

            IntPtr found = IntPtr.Zero;
            EnumWindows(
                (hWnd, _) =>
                {
                    if (IsOwnVisibleWindow(hWnd, myPid))
                    {
                        found = hWnd;
                        return false;
                    }

                    return true;
                },
                IntPtr.Zero);
            return found;
        }

        private static bool IsOwnVisibleWindow(IntPtr hWnd, uint myPid)
        {
            if (hWnd == IntPtr.Zero || !IsWindowVisible(hWnd))
            {
                return false;
            }

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != myPid)
            {
                return false;
            }

            if (!GetClientRect(hWnd, out RECT rect))
            {
                return false;
            }

            return (rect.Right - rect.Left) >= 100 && (rect.Bottom - rect.Top) >= 100;
        }

        private static int QueryMaxTouchContacts()
        {
            try
            {
                if (Application.platform != RuntimePlatform.WindowsPlayer)
                {
                    return 0;
                }

                return System.Math.Max(0, GetSystemMetrics(SM_MAXIMUMTOUCHES));
            }
            catch
            {
                return 0;
            }
        }

        private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            return IntPtr.Size == 8
                ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
                : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CallWindowProcW(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetPointerType(uint pointerId, out int pointerType);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();
    }
}
