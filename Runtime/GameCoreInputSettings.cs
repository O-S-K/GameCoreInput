using UnityEngine;
using UnityEngine.InputSystem;

namespace GameCore.Inputs
{
    [CreateAssetMenu(menuName = "GameCore/Input Settings", fileName = "GameCoreInputSettings")]
    [GameCoreSettings("Packages/Input")]
    public sealed class GameCoreInputSettings : ScriptableObject
    {
        [Tooltip("Needs a map named \"UI\" with Navigate, Submit and Cancel; every other map is gameplay. " +
                 "Empty: the project-wide actions, or else the Input System's default actions.")]
        public InputActionAsset Actions;

        public InputIconSet Icons;

        [Tooltip("Context when the game starts.")]
        public InputContext StartContext = InputContext.UI;

        [Tooltip("Stop gameplay input while a popup is open. Turn off if your popups do not interrupt the game.")]
        public bool PopupsUseUIContext = true;

        [Min(1f), Tooltip("Rebinding is cancelled after this many seconds (the only way out for gamepad players).")]
        public float RebindTimeoutSeconds = 8f;
    }
}
