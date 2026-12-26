using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameCore.Inputs
{
    /// <summary>Button icons per device. Missing icons fall back to the Gamepad entry, then to text.</summary>
    [CreateAssetMenu(menuName = "GameCore/Input Icon Set", fileName = "InputIconSet")]
    public sealed class InputIconSet : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public InputDeviceKind Device;
            [Tooltip("Control path without the device: buttonSouth, leftShoulder, dpad, leftStick, space, leftButton...")]
            public string Control;
            public Sprite Icon;
        }

        public List<Entry> Entries = new();

        public Sprite Find(InputDeviceKind device, string control)
        {
            Sprite fallback = null;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (!string.Equals(Entries[i].Control, control, StringComparison.OrdinalIgnoreCase)) continue;
                if (Entries[i].Device == device) return Entries[i].Icon;
                if (Entries[i].Device == InputDeviceKind.Gamepad && device > InputDeviceKind.Gamepad) fallback = Entries[i].Icon;
            }
            return fallback;
        }
    }
}
