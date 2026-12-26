using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

namespace GameCore.Inputs.Tests
{
    /// <summary>
    /// The raw reports PlayStation and Switch controllers send to a PC. The Input System converts them on the way in and
    /// ignores anything else, so pressing their controls directly would not test what a real controller does.
    /// </summary>
    internal static unsafe class HidReports
    {
        private const int Size = 64;

        /// <summary>Queues a report with this button held. False when the device does not use raw reports.</summary>
        public static bool Send(ButtonControl pressed) => Send(pressed.device, pressed);

        public static bool Send(InputDevice device, ButtonControl pressed = null)
        {
            byte* report = stackalloc byte[Size];
            for (int i = 0; i < Size; i++) report[i] = 0;
            string name = pressed == null ? "" : pressed.name;
            byte hat = name switch { "up" => 0, "right" => 2, "down" => 4, "left" => 6, _ => 8 };

            switch (device.layout)
            {
                case "DualShock4GamepadHID":
                case "DualSenseGamepadHID":
                    report[0] = 1;
                    for (int i = 1; i <= 4; i++) report[i] = 0x80; // sticks centred
                    report[device.layout == "DualShock4GamepadHID" ? 5 : 8] = (byte)(hat | name switch
                        { "buttonWest" => 0x10, "buttonSouth" => 0x20, "buttonEast" => 0x40, "buttonNorth" => 0x80, _ => 0 });
                    break;
                case "SwitchProControllerHID":
                    report[0] = 0x3F;
                    report[1] = name switch { "buttonSouth" => 1, "buttonEast" => 2, "buttonWest" => 4, "buttonNorth" => 8, _ => (byte)0 };
                    report[3] = hat;
                    for (int i = 5; i <= 11; i += 2) report[i] = 0x80;
                    break;
                default:
                    return false;
            }

            int size = sizeof(StateEvent) + Size;
            byte* buffer = stackalloc byte[size];
            var e = (StateEvent*)buffer;
            e->baseEvent = new InputEvent(StateEvent.Type, size, device.deviceId, InputState.currentTime);
            e->stateFormat = new FourCC('H', 'I', 'D');
            for (int i = 0; i < Size; i++) ((byte*)e->state)[i] = report[i];
            InputSystem.QueueEvent(new InputEventPtr((InputEvent*)buffer));
            return true;
        }
    }
}
