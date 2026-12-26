# GameCore Input

One input layer for mobile, PC and gamepads (`com.gamecore.input`), on top of the Unity Input System.

- **Knows what the player is using**, while playing: touch, keyboard/mouse, Xbox, PlayStation, Switch, or another gamepad.
  Stick drift, a bumped desk and Unity's on-screen sticks do not confuse it.
- **Menus work with keyboard and gamepad.** It drives the focus of `IUIService`: the top popup takes the focus and keeps it, the
  button that opened it gets it back, lists scroll along, Cancel goes back. Mouse and touch players see no highlight.
- **Gameplay and UI do not mix.** Jumping cannot click a HUD button, and a popup stops gameplay input until it closes.
- **Prompts** ("A", "Cross", "Space") as text or icon, **rebinding** with conflict check and saving, **rumble**, **lost controller** event.

## Install

Needs GameCoreFramework (with UI focus, see its changelog), UniTask and the Input System (installed automatically).

```json
"com.gamecore.input": "https://github.com/O-S-K/GameCoreInput.git"
```

In **Project Settings > Player > Active Input Handling** choose **Input System Package** or **Both**. Use *Both* while the project or
another package still calls `UnityEngine.Input`.

The Input Settings asset (also in the GameCore Hub, *Packages > Input*) and the installer show what is wrong with the setup, with a button to fix
it: the input handling, and missing menu actions. In Play Mode the settings show the device in use and the prompt of every action.

## Quick start

1. Add **GameCore/Input Installer** next to your `GameCoreRoot` (or `container.Install(new InputModuleInstaller(settings))`,
   after the UI and storage modules).
2. Optional: *Create > GameCore > Input Settings*, and assign your actions asset. It needs a map called **UI** with `Navigate`, `Submit`
   and `Cancel`; every other map is gameplay. Without an asset, the project-wide actions or Unity's default actions are used.
3. Tell it when gameplay starts and ends:

```csharp
using GameCore.Inputs;

var input = Core.Get<IInputService>();
input.Context = InputContext.Gameplay;   // level started
input.Context = InputContext.UI;         // main menu

Vector2 move = input.Actions.FindAction("Player/Move").ReadValue<Vector2>();
```

A `StandaloneInputModule` on the scene's EventSystem is replaced while playing. An `InputSystemUIInputModule` you added is left as it is.

## Prompts

Add **GameCore/Input Prompt** to a label, set the action (`Player/Jump`) and bind **On Text** to the text component's `text`.
For icons, fill an **Input Icon Set** and assign it in the settings; no controller art is included.

```csharp
label.text = $"Press {input.GetPrompt(jump)}";   // "Press A", "Press Cross", "Press Space"
```

**GameCore/Input Device Visibility** shows objects on some devices only, for example Unity's `OnScreenStick` on touch.

## Rebinding

```csharp
var result = await input.RebindAsync(jump);               // the binding of the device in use
if (result.Status == InputRebindStatus.Conflict) ShowMessage($"Already used by {result.Conflict.name}");
await input.RebindAsync(move, bindingIndex: 2);           // one direction of a composite
input.ResetBindings();
```

Bindings are saved through `IStorageService`. Escape cancels; gamepad players wait for the timeout in the settings.

## Controller unplugged

```csharp
Core.Events.Subscribe<GamepadLostEvent>(_ => OpenPauseMenu());
```

The package does not pause by itself: only the game knows whether it can.

## Good to know

- Steam Input presents every controller as an Xbox one, so prompts say "A" for a PlayStation pad while it is on.
- With Unity's default actions, "Submit" follows the controller: A on Xbox, Cross on PlayStation, A (on the right) on Switch.
  Gameplay bindings such as `buttonSouth` stay in the same place on every controller.
- Old DirectInput-only controllers appear in the Input System as a *Joystick*, not a *Gamepad*, and are not supported. Through Steam Input they
  work as an Xbox controller.
- Rumble on phones is not covered.

Tested with simulated devices; see the tests in `Tests/PlayMode` for the list of layouts.
