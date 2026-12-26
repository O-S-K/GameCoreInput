# GameCore Input: skill notes

Package `com.gamecore.input` (namespace `GameCore.Inputs`). Requires the framework and the Unity Input System.

- Service: `Core.Get<IInputService>()`. Installer: `InputModuleInstaller` / `InputInstallerBehaviour`.
- Read actions from `input.Actions.FindAction("Map/Action")`. Do not call `UnityEngine.Input`. Do not enable or disable action maps yourself; set
  `input.Context` (`Gameplay` / `UI`). An open popup switches to UI until it closes.
- Views need no code for gamepad. Set **Default Focus** on the view for a better first button. Buttons need a visible *Selected*
  state: `UIButtonJuice` or the Button's selected color.
- Do not call `EventSystem.SetSelectedGameObject` when opening views; the UI service does it.
- Back is handled (Escape, Android Back, B / Circle) through `IUIService.GoBackAsync`. Intercept with `IBackHandler` on the view.
- Prompts: `GetPrompt(action)` / `InputPrompt`. Never write "Press A" in a text.
- Events on `IEventBus`: `InputDeviceChangedEvent`, `GamepadLostEvent`.
- Everything is applied in `UnscaledTick`, one frame after the input event at most, and also while the game is paused.
