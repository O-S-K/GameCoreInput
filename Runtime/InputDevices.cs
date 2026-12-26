using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GameCore.Inputs
{
    /// <summary>What a device is and what its buttons are called.</summary>
    internal static class InputDevices
    {
        // Enough to ignore stick drift and trigger noise, low enough for a light push.
        private const float ActuationThreshold = 0.3f;

        // Xbox, PlayStation, Switch
        private static readonly Dictionary<string, (string, string, string)> s_Names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["buttonSouth"] = ("A", "Cross", "B"),
            ["buttonEast"] = ("B", "Circle", "A"),
            ["buttonWest"] = ("X", "Square", "Y"),
            ["buttonNorth"] = ("Y", "Triangle", "X"),
            ["leftShoulder"] = ("LB", "L1", "L"),
            ["rightShoulder"] = ("RB", "R1", "R"),
            ["leftTrigger"] = ("LT", "L2", "ZL"),
            ["rightTrigger"] = ("RT", "R2", "ZR"),
            ["leftStickPress"] = ("LS", "L3", "LS"),
            ["rightStickPress"] = ("RS", "R3", "RS"),
            ["start"] = ("Menu", "Options", "+"),
            ["select"] = ("View", "Share", "-"),
            ["leftStick"] = ("Left Stick", "Left Stick", "Left Stick"),
            ["rightStick"] = ("Right Stick", "Right Stick", "Right Stick"),
            ["dpad"] = ("D-Pad", "D-Pad", "D-Pad")
        };

        public static InputDeviceKind KindOf(Gamepad pad)
        {
            if (IsA(pad, "SwitchProControllerHID")) return InputDeviceKind.Switch;
            if (IsA(pad, "DualShockGamepad")) return InputDeviceKind.PlayStation;
            if (IsA(pad, "XInputController")) return InputDeviceKind.Xbox;

            // Android and WebGL report many controllers with a generic layout; only the product name tells them apart.
            string product = $"{pad.description.manufacturer} {pad.description.product}";
            if (Has(product, "DualSense") || Has(product, "DualShock") || Has(product, "Sony")) return InputDeviceKind.PlayStation;
            if (Has(product, "Nintendo") || Has(product, "Pro Controller")) return InputDeviceKind.Switch;
            if (Has(product, "Xbox") || Has(product, "Microsoft")) return InputDeviceKind.Xbox;
            return InputDeviceKind.Gamepad;
        }

        // By layout name: some of these classes are not compiled on every platform.
        private static bool IsA(InputDevice device, string layout) =>
            device.layout == layout || InputSystem.IsFirstLayoutBasedOnSecond(device.layout, layout);

        private static bool Has(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The virtual gamepad behind Unity's OnScreenStick / OnScreenButton, which is really touch.</summary>
        public static bool IsOnScreen(InputDevice device)
        {
            foreach (var usage in device.usages)
                if (usage == "OnScreen") return true;
            return false;
        }

        /// <summary>True when the event presses or pushes something; false for releases, drift and noise.</summary>
        public static bool IsActuated(InputEventPtr e, InputDevice device)
        {
            foreach (var _ in e.EnumerateChangedControls(device, ActuationThreshold)) return true;
            return false;
        }

        public static string NameOf(InputDeviceKind kind, string control)
        {
            if (s_Names.TryGetValue(control, out var names))
                return kind == InputDeviceKind.PlayStation ? names.Item2 : kind == InputDeviceKind.Switch ? names.Item3 : names.Item1;

            int slash = control.IndexOf('/');
            if (slash <= 0) return control;
            string part = control.Substring(slash + 1);
            return $"{NameOf(kind, control.Substring(0, slash))} {char.ToUpperInvariant(part[0])}{part.Substring(1)}";
        }

        /// <summary>"/XInputControllerWindows/dpad/up" to "dpad/up".</summary>
        public static string PathOnDevice(InputControl control)
        {
            string path = control.path;
            int slash = path.IndexOf('/', 1);
            return slash < 0 ? path : path.Substring(slash + 1);
        }
    }
}
