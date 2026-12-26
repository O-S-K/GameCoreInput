using System;
using System.IO;
using GameCore.Editor.Dashboard;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameCore.Inputs.Editor
{
    /// <summary>The settings, what is wrong with the project's input setup, and in Play Mode what the player is using.</summary>
    [CustomEditor(typeof(GameCoreInputSettings))]
    internal sealed class GameCoreInputSettingsEditor : UnityEditor.Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            DrawSetup(((GameCoreInputSettings)target).Actions);
            if (Application.isPlaying) DrawLive();
        }

        internal static void DrawSetup(InputActionAsset assigned)
        {
            EditorGUILayout.LabelField("Setup", EditorStyles.boldLabel);
            bool ok = true;

            int handling = InputSetup.ActiveInputHandling;
            if (handling == InputSetup.OldInput)
            {
                ok = false;
                Problem(MessageType.Error, "Active Input Handling is \"Input Manager (Old)\": GameCore Input gets no input.", "Use Both", () =>
                {
                    InputSetup.ActiveInputHandling = InputSetup.Both;
                    OfferRestart();
                });
            }
            else if (handling == InputSetup.Both && EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
            {
                ok = false;
                Problem(MessageType.Warning, "Active Input Handling is \"Both\", which Unity does not support on Android. " +
                    "Switch once no script calls UnityEngine.Input any more.", "Use new only", () =>
                {
                    if (!EditorUtility.DisplayDialog("Input System only", "Every script that still calls UnityEngine.Input will throw. Continue?", "Continue", "Cancel")) return;
                    InputSetup.ActiveInputHandling = InputSetup.NewInput;
                    OfferRestart();
                });
            }
#if !ENABLE_INPUT_SYSTEM
            else
            {
                ok = false;
                Problem(MessageType.Warning, "Active Input Handling changed. Restart the Editor to use it.", "Restart", OfferRestart);
            }
#endif

            InputActionAsset actions = assigned != null ? assigned : InputSystem.actions;
            if (actions != null)
            {
                var missing = InputSetup.MissingUiActions(actions);
                if (missing.Count > 0)
                {
                    ok = false;
                    Problem(MessageType.Error, $"'{actions.name}' has no UI/{string.Join(", UI/", missing)}: menus will not work with keyboard or gamepad.",
                        "Add them", () =>
                        {
                            if (!InputSetup.RepairFile(actions)) Debug.LogWarning($"'{actions.name}' is not an .inputactions file under Assets. Add the actions by hand.", actions);
                        });
                }
            }

            if (ok) EditorGUILayout.HelpBox("Nothing to fix.", MessageType.Info);
            string used = assigned != null ? $"'{assigned.name}'" : actions != null ? $"the project-wide actions ('{actions.name}')" : "Unity's default actions";
            EditorGUILayout.LabelField("Uses " + used + ".", EditorStyles.wordWrappedMiniLabel);
        }

        private static void DrawLive()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Now", EditorStyles.boldLabel);
            InputService input = InputService.Active;
            if (input == null)
            {
                EditorGUILayout.HelpBox("The service is not running. Add \"GameCore/Input Installer\" next to your GameCoreRoot, or install InputModuleInstaller in code.", MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("Device", input.Device.ToString());
            EditorGUILayout.LabelField("Context", input.ActiveContext == input.Context ? input.Context.ToString() : $"{input.ActiveContext} (a popup is open)");
            foreach (InputActionMap map in input.Actions.actionMaps)
                foreach (InputAction action in map.actions)
                {
                    string prompt = input.GetPrompt(action);
                    if (!string.IsNullOrEmpty(prompt)) EditorGUILayout.LabelField($"{map.name}/{action.name}", action.IsPressed() ? prompt + "  (pressed)" : prompt);
                }
            using (new EditorGUI.DisabledScope(!input.IsGamepad))
                if (GUILayout.Button("Test rumble", GUILayout.Width(110f))) input.Rumble(0.5f, 0.5f, 0.3f);

            if (Event.current.type == EventType.Repaint) GameCoreEditorUI.Repaint(); // the Hub does not ask RequiresConstantRepaint
        }

        private static void Problem(MessageType type, string message, string button, Action fix)
        {
            EditorGUILayout.HelpBox(message, type);
            // After the layout is finished: fixes import assets and open dialogs.
            if (GUILayout.Button(button, GUILayout.Width(110f))) EditorApplication.delayCall += () => fix();
        }

        private static void OfferRestart()
        {
            if (EditorUtility.DisplayDialog("Restart the Editor", "Active Input Handling is applied when the Editor starts.", "Restart now", "Later"))
                EditorApplication.OpenProject(Directory.GetCurrentDirectory()); // asks to save open scenes
        }
    }

    /// <summary>Shows the setup problems on the installer too, because the settings asset is optional.</summary>
    [CustomEditor(typeof(InputInstallerBehaviour))]
    internal sealed class InputInstallerBehaviourEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            var settings = serializedObject.FindProperty("_settings").objectReferenceValue as GameCoreInputSettings;
            GameCoreInputSettingsEditor.DrawSetup(settings != null ? settings.Actions : null);
        }
    }
}
