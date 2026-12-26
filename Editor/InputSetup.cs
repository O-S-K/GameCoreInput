using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: InternalsVisibleTo("GameCore.Input.Tests.EditMode")]

namespace GameCore.Inputs.Editor
{
    /// <summary>What GameCore Input needs from the project, and how to repair it.</summary>
    internal static class InputSetup
    {
        public const int OldInput = 0, NewInput = 1, Both = 2;
        private static readonly string[] s_UiActions = { "Navigate", "Submit", "Cancel" };

        /// <summary>Project Settings > Player > Active Input Handling, which has no public API.</summary>
        public static int ActiveInputHandling
        {
            get => PlayerSettingsObject().FindProperty("activeInputHandler").intValue;
            set
            {
                var settings = PlayerSettingsObject();
                settings.FindProperty("activeInputHandler").intValue = value;
                settings.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
            }
        }

        private static SerializedObject PlayerSettingsObject() => new(Resources.FindObjectsOfTypeAll<PlayerSettings>()[0]);

        /// <summary>Names of the menu actions the asset does not have.</summary>
        public static List<string> MissingUiActions(InputActionAsset asset)
        {
            var missing = new List<string>();
            foreach (string name in s_UiActions)
                if (asset.FindAction("UI/" + name) == null) missing.Add(name);
            return missing;
        }

        /// <summary>Copies the missing menu actions, with their bindings, from Unity's default actions.</summary>
        public static void AddMissingUiActions(InputActionAsset asset)
        {
            InputActionAsset defaults = new DefaultInputActions().asset;
            foreach (string name in MissingUiActions(asset))
            {
                InputAction source = defaults.FindAction("UI/" + name, throwIfNotFound: true);
                InputActionMap map = asset.FindActionMap("UI") ?? asset.AddActionMap("UI");
                InputAction action = map.AddAction(name, source.type, expectedControlLayout: source.expectedControlType);
                foreach (InputBinding binding in source.bindings)
                {
                    InputBinding copy = binding;
                    copy.id = System.Guid.NewGuid();
                    copy.groups = ""; // the asset may name its control schemes differently
                    action.AddBinding(copy);
                }
            }
            Object.DestroyImmediate(defaults); // its Dispose() only works in Play Mode
        }

        /// <summary>The same for an asset on disk. Returns false when it is not an .inputactions file of the project.</summary>
        public static bool RepairFile(InputActionAsset asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (!path.StartsWith("Assets/") || Path.GetExtension(path) != ".inputactions") return false;

            InputActionAsset copy = InputActionAsset.FromJson(File.ReadAllText(path));
            AddMissingUiActions(copy);
            File.WriteAllText(path, copy.ToJson());
            Object.DestroyImmediate(copy);
            AssetDatabase.ImportAsset(path);
            return true;
        }
    }
}
