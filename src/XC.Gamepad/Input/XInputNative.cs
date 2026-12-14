#nullable enable
using System;
using System.Runtime.InteropServices;

namespace XC.Gamepad.Input
{
    /// <summary>XInput digital button bitmask flags.</summary>
    [Flags]
    internal enum XInputButtons : ushort
    {
        None = 0,
        DPadUp = 0x0001,
        DPadDown = 0x0002,
        DPadLeft = 0x0004,
        DPadRight = 0x0008,
        Start = 0x0010,
        Back = 0x0020,
        LeftThumb = 0x0040,
        RightThumb = 0x0080,
        LeftShoulder = 0x0100,
        RightShoulder = 0x0200,
        A = 0x1000,
        B = 0x2000,
        X = 0x4000,
        Y = 0x8000,
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct XInputGamepadRaw
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct XInputStateRaw
    {
        public uint PacketNumber;
        public XInputGamepadRaw Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct XInputVibrationRaw
    {
        public ushort LeftMotorSpeed;
        public ushort RightMotorSpeed;
    }

    /// <summary>
    /// Clean-room P/Invoke wrapper for Windows built-in XInput (<c>xinput1_4.dll</c> with fallback to <c>xinput9_1_0.dll</c>).
    /// Never requires shipping any third-party native DLL.
    /// </summary>
    internal static class XInputNative
    {
        private const uint ErrorSuccess = 0;

        private enum Backend
        {
            Unknown,
            XInput14,
            XInput910,
            Unavailable,
        }

        private static Backend _backend = Backend.Unknown;

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState14(uint userIndex, out XInputStateRaw state);

        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        private static extern uint SetState14(uint userIndex, ref XInputVibrationRaw vibration);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState910(uint userIndex, out XInputStateRaw state);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")]
        private static extern uint SetState910(uint userIndex, ref XInputVibrationRaw vibration);

        public static bool IsAvailable => _backend != Backend.Unavailable;

        public static bool TryGetState(uint userIndex, out XInputStateRaw state)
        {
            state = default;
            if (userIndex > 3 || _backend == Backend.Unavailable)
            {
                return false;
            }

            if (_backend == Backend.Unknown || _backend == Backend.XInput14)
            {
                try
                {
                    uint rc = GetState14(userIndex, out state);
                    _backend = Backend.XInput14;
                    return rc == ErrorSuccess;
                }
                catch (DllNotFoundException)
                {
                    _backend = Backend.XInput910;
                }
                catch (EntryPointNotFoundException)
                {
                    _backend = Backend.XInput910;
                }
                catch
                {
                    _backend = Backend.Unavailable;
                    return false;
                }
            }

            if (_backend == Backend.XInput910)
            {
                try
                {
                    return GetState910(userIndex, out state) == ErrorSuccess;
                }
                catch
                {
                    _backend = Backend.Unavailable;
                    return false;
                }
            }

            return false;
        }

        public static void SetVibration(uint userIndex, ushort leftMotor, ushort rightMotor)
        {
            if (userIndex > 3 || _backend == Backend.Unavailable)
            {
                return;
            }

            var vib = new XInputVibrationRaw
            {
                LeftMotorSpeed = leftMotor,
                RightMotorSpeed = rightMotor,
            };

            try
            {
                if (_backend == Backend.XInput14 || _backend == Backend.Unknown)
                {
                    SetState14(userIndex, ref vib);
                    _backend = Backend.XInput14;
                    return;
                }

                if (_backend == Backend.XInput910)
                {
                    SetState910(userIndex, ref vib);
                }
            }
            catch (DllNotFoundException)
            {
                _backend = Backend.Unavailable;
            }
            catch (EntryPointNotFoundException)
            {
                _backend = Backend.Unavailable;
            }
            catch
            {
                // Ignore transient vibration errors when a controller disconnects mid-frame.
            }
        }
    }
}
