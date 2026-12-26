using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using GameCore.Abstractions;
using GameCore.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GameCore.Inputs.Tests
{
    /// <summary>Drives the real services with simulated devices, one layout per platform and controller.</summary>
    public sealed class InputPlayModeTests : InputTestFixture
    {
        // Layouts registered in the Windows Editor; the iOS and Android ones are what those devices report.
        private static readonly object[] s_Pads =
        {
            new object[] { "XInputControllerWindows", InputDeviceKind.Xbox, "A", "B", "A" },
            new object[] { "XboxOneGamepadAndroid", InputDeviceKind.Xbox, "A", "B", "A" },
            new object[] { "XboxOneGampadiOS", InputDeviceKind.Xbox, "A", "B", "A" },
            new object[] { "DualShock4GamepadHID", InputDeviceKind.PlayStation, "Cross", "Circle", "Cross" },
            new object[] { "DualSenseGamepadHID", InputDeviceKind.PlayStation, "Cross", "Circle", "Cross" },
            new object[] { "DualShock4GamepadAndroid", InputDeviceKind.PlayStation, "Cross", "Circle", "Cross" },
            new object[] { "DualSenseGampadiOS", InputDeviceKind.PlayStation, "Cross", "Circle", "Cross" },
            new object[] { "SwitchProControllerHID", InputDeviceKind.Switch, "A", "B", "B" },
            new object[] { "AndroidGamepadWithDpadButtons", InputDeviceKind.Gamepad, "A", "B", "A" },
            new object[] { "Gamepad", InputDeviceKind.Gamepad, "A", "B", "A" }
        };

        private static readonly string[] s_PadLayouts = Array.ConvertAll(s_Pads, p => (string)((object[])p)[0]);

        private InputRig _rig;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private int _frameRate;

        private InputService Input => _rig.Input;

        private void Boot(IStorageBackend backend = null, bool oldInputModule = false, IUITransition transition = null)
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _rig = InputRig.Create(backend, oldInputModule, transition);
        }

        public override void Setup()
        {
            base.Setup();
            // Batch mode reaches thousands of frames per second, and some of those pass without an input update.
            _frameRate = Application.targetFrameRate;
            Application.targetFrameRate = 200;
        }

        public override void TearDown()
        {
            Application.targetFrameRate = _frameRate;
            if (_rig != null) UnityEngine.Object.DestroyImmediate(_rig.gameObject);
            _rig = null;
            base.TearDown();
        }

        private static IEnumerator Frames(int count = 3)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Seconds(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private IEnumerator Tap(ButtonControl button)
        {
            if (!HidReports.Send(button)) Press(button);
            yield return Frames();
            if (!HidReports.Send(button.device)) Release(button);
            yield return Frames();
        }

        // Nintendo swaps them: A is on the right.
        private static ButtonControl SubmitOf(Gamepad pad) => pad.layout == "SwitchProControllerHID" ? pad.buttonEast : pad.buttonSouth;
        private static ButtonControl CancelOf(Gamepad pad) => pad.layout == "SwitchProControllerHID" ? pad.buttonSouth : pad.buttonEast;

        private IEnumerator Click(Component target)
        {
            Move(_mouse.position, InputRig.Center(target), new Vector2(50f, 50f));
            yield return Frames();
            yield return Tap(_mouse.leftButton);
        }

        private IEnumerator OpenMenu()
        {
            _rig.Ui.Open<MenuView>();
            yield return Frames();
        }

        private MenuView Menu => _rig.Ui.Get<MenuView>();
        private DialogView Dialog => _rig.Ui.Get<DialogView>();

        // ---- Detection ------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Every_controller_is_recognised_with_its_button_names([ValueSource(nameof(s_Pads))] object[] pad)
        {
            Boot();
            var events = new List<InputDeviceKind>();
            _rig.Events.Subscribe<InputDeviceChangedEvent>(e => events.Add(e.Device));
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);

            var device = (Gamepad)InputSystem.AddDevice((string)pad[0]);
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device, "Plugging it in is not using it.");

            yield return Tap(device.buttonNorth);
            Assert.AreEqual(pad[1], Input.Device);
            Assert.AreEqual(new[] { (InputDeviceKind)pad[1] }, events);
            Assert.AreEqual(pad[2], Input.GetPrompt(_rig.Actions.FindAction("UI/Submit")));
            Assert.AreEqual(pad[3], Input.GetPrompt(_rig.Actions.FindAction("UI/Cancel")));
            Assert.AreEqual(pad[4], Input.GetPrompt(_rig.Jump));
            Assert.AreEqual("Left Stick", Input.GetPrompt(_rig.Actions.FindAction("Player/Move")));
        }

        [TestCase("Sony Interactive Entertainment", "DualSense Wireless Controller", InputDeviceKind.PlayStation)]
        [TestCase("Nintendo", "Pro Controller", InputDeviceKind.Switch)]
        [TestCase("Microsoft", "Xbox Wireless Controller", InputDeviceKind.Xbox)]
        [TestCase("8BitDo", "Lite 2", InputDeviceKind.Gamepad)]
        public void Generic_layouts_are_told_apart_by_product_name(string manufacturer, string product, InputDeviceKind expected)
        {
            InputSystem.RegisterLayoutMatcher("Gamepad", new UnityEngine.InputSystem.Layouts.InputDeviceMatcher().WithInterface("Test"));
            var pad = (Gamepad)InputSystem.AddDevice(new UnityEngine.InputSystem.Layouts.InputDeviceDescription
                { interfaceName = "Test", manufacturer = manufacturer, product = product });
            Assert.AreEqual(expected, InputDevices.KindOf(pad));
        }

        [UnityTest]
        public IEnumerator Stick_drift_and_a_bumped_mouse_do_not_switch_the_device()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            Set(pad.leftStick, new Vector2(0.15f, 0.1f));
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);

            Set(pad.leftStick, new Vector2(0.9f, 0f));
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.Gamepad, Input.Device);

            Move(_mouse.position, new Vector2(1f, 1f), new Vector2(1f, 1f));
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.Gamepad, Input.Device);

            Move(_mouse.position, new Vector2(60f, 1f), new Vector2(59f, 0f));
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);

            Set(pad.leftStick, Vector2.zero);
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device, "Letting go is not using it.");
        }

        [UnityTest]
        public IEnumerator Player_can_move_between_all_devices()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            var screen = InputSystem.AddDevice<Touchscreen>();
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(InputDeviceKind.Gamepad, Input.Device);
            BeginTouch(1, new Vector2(5f, 5f), screen: screen);
            yield return Frames();
            EndTouch(1, new Vector2(5f, 5f), screen: screen);
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.Touch, Input.Device);
            Assert.AreEqual("", Input.GetPrompt(_rig.Jump));
            yield return Tap(_keyboard.spaceKey);
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);
            Assert.AreEqual("Space", Input.GetPrompt(_rig.Jump));
            Assert.AreEqual("W/S/A/D", Input.GetPrompt(_rig.Actions.FindAction("Player/Move")));
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(InputDeviceKind.Gamepad, Input.Device);
        }

        [UnityTest]
        public IEnumerator On_screen_stick_counts_as_touch_and_hides_for_other_devices()
        {
            Boot();
            var parent = new GameObject("Touch controls", typeof(Canvas)).AddComponent<InputDeviceVisibility>();
            var stick = new GameObject("Button", typeof(RectTransform), typeof(OnScreenButton));
            stick.transform.SetParent(parent.transform, false);
            var button = stick.GetComponent<OnScreenButton>();
            button.controlPath = "<Gamepad>/buttonSouth";
            parent.Configure(true, false, false, stick);
            Assert.IsFalse(stick.activeSelf);

            BeginTouch(1, new Vector2(5f, 5f), screen: InputSystem.AddDevice<Touchscreen>());
            yield return Frames();
            Assert.IsTrue(stick.activeSelf);

            ((IPointerDownHandler)button).OnPointerDown(new PointerEventData(EventSystem.current));
            InputSystem.Update();
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.Touch, Input.Device);

            yield return Tap(_keyboard.spaceKey);
            yield return Frames(10);
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);
            Assert.IsFalse(stick.activeSelf, "Hiding the stick must not count as using it.");
            UnityEngine.Object.DestroyImmediate(parent.gameObject);
        }

        [UnityTest]
        public IEnumerator Losing_the_controller_is_reported_once_and_falls_back()
        {
            Boot();
            int lost = 0;
            _rig.Events.Subscribe<GamepadLostEvent>(_ => lost++);
            var used = InputSystem.AddDevice<Gamepad>();
            var spare = InputSystem.AddDevice<Gamepad>();
            yield return Tap(used.buttonSouth);
            InputSystem.RemoveDevice(spare);
            yield return Frames();
            Assert.AreEqual(0, lost, "Another controller was unplugged.");
            Input.Rumble(1f, 1f, 5f);
            InputSystem.RemoveDevice(used);
            yield return Frames();
            Assert.AreEqual(1, lost);
            Assert.AreEqual(InputDeviceKind.KeyboardMouse, Input.Device);
        }

        // ---- Menus ----------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Menu_can_be_used_with_only_a_controller([ValueSource(nameof(s_PadLayouts))] string layout)
        {
            Boot();
            var pad = (Gamepad)InputSystem.AddDevice(layout);
            yield return OpenMenu();
            Assert.IsNull(_rig.Selected, "Nothing is highlighted for mouse players.");
            yield return RunMenu(pad.dpad.down, pad.dpad.right, SubmitOf(pad), CancelOf(pad));
        }

        [UnityTest]
        public IEnumerator Menu_can_be_used_with_only_a_keyboard()
        {
            Boot();
            yield return OpenMenu();
            yield return RunMenu(_keyboard.downArrowKey, _keyboard.rightArrowKey, _keyboard.enterKey, _keyboard.escapeKey);
        }

        private IEnumerator RunMenu(ButtonControl down, ButtonControl right, ButtonControl submit, ButtonControl cancel)
        {
            Menu.Buttons[1].onClick.AddListener(() => _rig.Ui.Open<DialogView>());

            yield return Tap(down);
            Assert.AreSame(Menu.Buttons[0].gameObject, _rig.Selected, "The first press only shows the focus.");
            yield return Tap(down);
            Assert.AreSame(Menu.Buttons[1].gameObject, _rig.Selected);

            yield return Tap(submit);
            Assert.AreEqual(new[] { 1 }, Menu.Clicks);
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>());
            Assert.AreSame(Dialog.Buttons[0].gameObject, _rig.Selected, "The popup takes the focus.");

            yield return Tap(right);
            Assert.AreSame(Dialog.Buttons[0].gameObject, _rig.Selected, "The focus cannot leave the popup.");
            yield return Tap(down);
            Assert.AreSame(Dialog.Buttons[1].gameObject, _rig.Selected);
            yield return Tap(submit);
            Assert.AreEqual(new[] { 1 }, Dialog.Clicks);
            Assert.AreEqual(new[] { 1 }, Menu.Clicks);

            yield return Tap(cancel);
            Assert.IsFalse(_rig.Ui.IsOpen<DialogView>());
            Assert.AreSame(Menu.Buttons[1].gameObject, _rig.Selected, "The focus returns to the button that opened the popup.");
            yield return Tap(down);
            Assert.AreSame(Menu.Buttons[2].gameObject, _rig.Selected, "The menu can be navigated again.");
        }

        [UnityTest]
        public IEnumerator Menu_can_be_used_with_only_a_mouse()
        {
            Boot();
            yield return OpenMenu();
            yield return Click(Menu.Buttons[2]);
            Assert.AreEqual(new[] { 2 }, Menu.Clicks);
            Assert.IsNull(_rig.Selected, "No highlight stays behind.");
        }

        [UnityTest]
        public IEnumerator Menu_can_be_used_with_only_touch()
        {
            Boot();
            var screen = InputSystem.AddDevice<Touchscreen>();
            yield return OpenMenu();
            var position = InputRig.Center(Menu.Buttons[1]);
            BeginTouch(1, position, screen: screen);
            yield return Frames();
            EndTouch(1, position, screen: screen);
            yield return Frames();
            Assert.AreEqual(new[] { 1 }, Menu.Clicks);
            Assert.AreEqual(InputDeviceKind.Touch, Input.Device);
            Assert.IsNull(_rig.Selected);
        }

        [UnityTest]
        public IEnumerator Old_input_module_in_the_scene_is_replaced()
        {
            Boot(oldInputModule: true);
            yield return OpenMenu();
            Assert.IsNull(_rig.EventSystem.GetComponent<StandaloneInputModule>());
            Assert.IsNotNull(_rig.EventSystem.GetComponent<InputSystemUIInputModule>());
            yield return Click(Menu.Buttons[0]);
            Assert.AreEqual(new[] { 0 }, Menu.Clicks);
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return Tap(pad.dpad.down);
            yield return Tap(pad.dpad.down);
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(new[] { 0, 1 }, Menu.Clicks);
        }

        [UnityTest]
        public IEnumerator Disabled_button_gives_the_focus_away_and_other_canvases_keep_theirs()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return OpenMenu();
            yield return Tap(pad.dpad.down);
            Menu.Buttons[0].interactable = false; // bought
            yield return Frames();
            Assert.AreSame(Menu.Buttons[1].gameObject, _rig.Selected);

            var other = new GameObject("Tutorial", typeof(Canvas));
            var ok = new GameObject("Ok", typeof(RectTransform), typeof(Button));
            ok.transform.SetParent(other.transform, false);
            _rig.EventSystem.SetSelectedGameObject(ok);
            yield return Frames();
            Assert.AreSame(ok, _rig.Selected);
            UnityEngine.Object.DestroyImmediate(other);
            yield return Frames();
            Assert.AreSame(Menu.Buttons[1].gameObject, _rig.Selected);
        }

        private sealed class SlowTransition : IUITransition
        {
            public async UniTask PlayShowAsync(GameObject viewObject, CancellationToken ct) => await UniTask.DelayFrame(12, cancellationToken: ct);
            public UniTask PlayHideAsync(GameObject viewObject, CancellationToken ct) => UniTask.CompletedTask;
        }

        [UnityTest]
        public IEnumerator Mashing_a_button_during_a_transition_does_nothing()
        {
            Boot(transition: new SlowTransition());
            var pad = InputSystem.AddDevice<Gamepad>();
            _rig.Ui.Open<MenuView>();
            yield return Frames(20);
            yield return Tap(pad.dpad.down);
            Menu.Buttons[0].onClick.AddListener(() => _rig.Ui.Open<DialogView>());
            yield return Tap(pad.buttonSouth);
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(1, Menu.Clicks.Count);
            Assert.AreEqual(0, Dialog.Clicks.Count);
            yield return Tap(pad.buttonEast);
            yield return Frames(20);
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>(), "Back was pressed during the transition.");
        }

        [UnityTest]
        public IEnumerator Cancel_first_leaves_a_text_field_or_dropdown()
        {
            Boot();
            _rig.Ui.Open<MenuView>();
            _rig.Ui.Open<DialogView>();
            yield return Frames();

            var field = DefaultControls.CreateInputField(new DefaultControls.Resources()).GetComponent<InputField>();
            field.transform.SetParent(Dialog.transform, false);
            yield return Tap(_keyboard.downArrowKey);
            _rig.EventSystem.SetSelectedGameObject(field.gameObject);
            field.ActivateInputField();
            yield return Frames();
            Assert.IsTrue(field.isFocused);
            yield return Tap(_keyboard.escapeKey);
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>(), "Escape ends typing.");
            field.DeactivateInputField();
            yield return Frames();

            var dropdown = DefaultControls.CreateDropdown(new DefaultControls.Resources()).GetComponent<Dropdown>();
            dropdown.transform.SetParent(Dialog.transform, false);
            yield return Frames();
            dropdown.Show();
            yield return Frames();
            StringAssert.StartsWith("Item", _rig.Selected.name);
            yield return Tap(_keyboard.escapeKey);
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>(), "Escape closes the list.");

            _rig.EventSystem.SetSelectedGameObject(dropdown.gameObject);
            yield return Seconds(0.3f); // the list fades out
            yield return Tap(_keyboard.escapeKey);
            Assert.IsFalse(_rig.Ui.IsOpen<DialogView>());
        }

        [UnityTest]
        public IEnumerator Android_back_goes_back_without_leaving_touch()
        {
            Boot();
            _rig.Ui.Open<MenuView>();
            _rig.Ui.Open<DialogView>();
            BeginTouch(1, new Vector2(1f, 1f), screen: InputSystem.AddDevice<Touchscreen>());
            yield return Frames();
            EndTouch(1, new Vector2(1f, 1f));
            yield return Frames();
            Assert.AreEqual(InputDeviceKind.Touch, Input.Device);
            yield return Tap(_keyboard.escapeKey); // how Android reports Back
            Assert.IsFalse(_rig.Ui.IsOpen<DialogView>());
            Assert.AreEqual(InputDeviceKind.Touch, Input.Device, "The on-screen controls must stay.");
        }

        [UnityTest]
        public IEnumerator Escape_closes_a_dropdown_opened_with_the_mouse()
        {
            Boot();
            _rig.Ui.Open<MenuView>();
            _rig.Ui.Open<DialogView>();
            var dropdown = DefaultControls.CreateDropdown(new DefaultControls.Resources()).GetComponent<Dropdown>();
            dropdown.transform.SetParent(Dialog.transform, false);
            InputRig.Place(dropdown.gameObject, new Vector2(0.6f, 0.8f), new Vector2(0.9f, 0.9f));
            yield return Frames();
            yield return Click(dropdown);
            yield return Frames(10);
            Assert.IsNotNull(dropdown.transform.Find("Dropdown List"));
            yield return Tap(_keyboard.escapeKey);
            yield return Seconds(0.3f);
            Assert.IsNull(dropdown.transform.Find("Dropdown List"));
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>());
        }

        [UnityTest]
        public IEnumerator Menus_and_gameplay_keep_working_after_the_scene_brings_a_new_event_system([Values] bool oldInputModule)
        {
            Boot(oldInputModule: oldInputModule);
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return OpenMenu();
            yield return Tap(pad.dpad.down);
            UnityEngine.Object.Destroy(_rig.EventSystem.gameObject);
            yield return Frames();
            var next = new GameObject("Next EventSystem", typeof(EventSystem));
            if (oldInputModule) next.AddComponent<StandaloneInputModule>();
            else next.AddComponent<InputSystemUIInputModule>();
            EventSystem.current = _rig.EventSystem = next.GetComponent<EventSystem>(); // GameCore Debug may have made its own
            yield return Frames();

            yield return Tap(pad.dpad.down);
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(1, Menu.Clicks.Count);
            int jumps = 0;
            _rig.Jump.performed += _ => jumps++;
            Input.Context = InputContext.Gameplay;
            yield return Frames();
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(1, jumps);
            UnityEngine.Object.DestroyImmediate(next);
        }

        // ---- Gameplay -------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Gameplay_buttons_do_not_click_the_hud_and_popups_stop_gameplay()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            int jumps = 0;
            _rig.Jump.performed += _ => jumps++;
            yield return OpenMenu(); // stands in for the HUD
            Assert.IsFalse(_rig.Jump.enabled);
            Input.Context = InputContext.Gameplay;
            yield return Frames();

            yield return Tap(pad.dpad.down);
            yield return Tap(pad.buttonSouth);
            yield return Tap(_keyboard.enterKey);
            Assert.AreEqual(1, jumps);
            Assert.AreEqual(0, Menu.Clicks.Count);
            Assert.IsNull(_rig.Selected);
            yield return Click(Menu.Buttons[2]);
            Assert.AreEqual(new[] { 2 }, Menu.Clicks, "Pointers can still use the HUD.");

            _rig.Ui.Open<DialogView>();
            yield return Frames();
            Assert.AreEqual(InputContext.UI, Input.ActiveContext);
            Dialog.Buttons[0].onClick.AddListener(() => _rig.Ui.Close<DialogView>());
            yield return Tap(pad.buttonSouth); // shows the focus
            yield return Tap(pad.buttonSouth);
            Assert.IsFalse(_rig.Ui.IsOpen<DialogView>());
            Assert.AreEqual(InputContext.Gameplay, Input.ActiveContext);
            Assert.AreEqual(1, jumps, "The press that closed the popup must not jump.");
            yield return Tap(pad.buttonSouth);
            Assert.AreEqual(2, jumps);
        }

        [UnityTest]
        public IEnumerator Rumble_stops_by_itself()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            var speeds = new List<float>();
            WatchRumble(pad, speeds);
            Input.Rumble(0.5f, 1f, 1f);
            Assert.AreEqual(0, speeds.Count, "The player is on the keyboard.");
            yield return Tap(pad.buttonSouth);
            Input.Rumble(0.5f, 1f, 0.05f);
            yield return Seconds(0.2f);
            Assert.AreEqual(new[] { 0.5f, 0f }, speeds);
            Input.RumbleEnabled = false;
            Input.Rumble(0.5f, 1f, 0.05f);
            Assert.AreEqual(2, speeds.Count);
        }

        private static unsafe void WatchRumble(Gamepad pad, List<float> speeds) => InputSystem.onDeviceCommand += (device, command) =>
        {
            if (device != pad || command->type != new UnityEngine.InputSystem.Utilities.FourCC('R', 'M', 'B', 'L')) return null;
            speeds.Add(*(float*)command->payloadPtr);
            return InputDeviceCommand.GenericSuccess;
        };

        // ---- Rebinding ------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Rebinding_is_saved_and_does_not_click_the_menu([ValueSource(nameof(s_PadLayouts))] string layout)
        {
            var disk = new MemoryBackend();
            Boot(disk);
            var pad = (Gamepad)InputSystem.AddDevice(layout);
            yield return OpenMenu();
            yield return Tap(pad.dpad.down);
            var task = default(UniTask<InputRebindResult>.Awaiter);
            Menu.Buttons[0].onClick.AddListener(() => task = Input.RebindAsync(_rig.Jump).GetAwaiter());

            yield return Tap(SubmitOf(pad));
            Assert.IsFalse(task.IsCompleted, "The press that started rebinding is not the answer.");
            yield return Tap(_keyboard.kKey);
            Assert.IsFalse(task.IsCompleted, "A key cannot replace a controller button.");
            yield return Tap(pad.buttonNorth);
            yield return Seconds(0.1f);
            Assert.IsTrue(task.IsCompleted);
            Assert.AreEqual(InputRebindStatus.Completed, task.GetResult().Status);
            Assert.AreEqual("<Gamepad>/buttonNorth", _rig.Jump.bindings[0].effectivePath);
            Assert.AreEqual("<Keyboard>/space", _rig.Jump.bindings[1].effectivePath);
            Assert.AreEqual(1, Menu.Clicks.Count);

            string prompt = Input.GetPrompt(_rig.Jump);
            UnityEngine.Object.DestroyImmediate(_rig.gameObject);
            _rig = InputRig.Create(disk);
            yield return Tap(pad.buttonWest);
            Assert.AreEqual("<Gamepad>/buttonNorth", _rig.Jump.bindings[0].effectivePath, "Loaded by the next session.");
            Assert.AreEqual(prompt, Input.GetPrompt(_rig.Jump));

            Input.ResetBindings();
            Assert.AreEqual("<Gamepad>/buttonSouth", _rig.Jump.bindings[0].effectivePath);
        }

        [UnityTest]
        public IEnumerator Rebinding_to_the_submit_button_does_not_click_the_menu()
        {
            Boot();
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return OpenMenu();
            yield return Tap(pad.dpad.down);
            _rig.Jump.ApplyBindingOverride(0, "<Gamepad>/buttonNorth");
            var task = Input.RebindAsync(_rig.Jump).GetAwaiter();
            yield return Frames();
            yield return Tap(pad.buttonSouth);
            yield return Seconds(0.1f);
            Assert.AreEqual(InputRebindStatus.Completed, task.GetResult().Status);
            Assert.AreEqual("<Gamepad>/buttonSouth", _rig.Jump.bindings[0].effectivePath);
            Assert.AreEqual(0, Menu.Clicks.Count);
        }

        [UnityTest]
        public IEnumerator Rebinding_refuses_conflicts_and_can_be_cancelled()
        {
            Boot();
            _rig.Ui.Open<MenuView>();
            _rig.Ui.Open<DialogView>();
            yield return Tap(_keyboard.leftCtrlKey);

            var task = Input.RebindAsync(_rig.Jump).GetAwaiter();
            yield return Tap(_keyboard.leftShiftKey);
            yield return Seconds(0.1f);
            var result = task.GetResult();
            Assert.AreEqual(InputRebindStatus.Conflict, result.Status);
            Assert.AreEqual("Dash", result.Conflict.name);
            Assert.AreEqual("<Keyboard>/space", _rig.Jump.bindings[1].effectivePath);

            task = Input.RebindAsync(_rig.Jump).GetAwaiter();
            yield return Tap(_keyboard.escapeKey);
            Assert.AreEqual(InputRebindStatus.Cancelled, task.GetResult().Status);
            Assert.IsTrue(_rig.Ui.IsOpen<DialogView>(), "Escape only cancels rebinding.");

            using var cts = new CancellationTokenSource();
            task = Input.RebindAsync(_rig.Jump, ct: cts.Token).GetAwaiter();
            cts.Cancel();
            Assert.AreEqual(InputRebindStatus.Cancelled, task.GetResult().Status);

            task = Input.RebindAsync(_rig.Jump).GetAwaiter();
            currentTime += 5;
            InputSystem.Update();
            yield return Frames();
            Assert.IsTrue(task.IsCompleted, "Times out.");
            Assert.AreEqual(InputRebindStatus.Cancelled, task.GetResult().Status);

            BeginTouch(1, Vector2.one, screen: InputSystem.AddDevice<Touchscreen>());
            yield return Frames();
            Assert.AreEqual(InputRebindStatus.Unavailable, Input.RebindAsync(_rig.Jump).GetAwaiter().GetResult().Status);
        }
    }
}
