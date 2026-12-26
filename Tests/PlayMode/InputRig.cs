using System;
using System.Collections.Generic;
using GameCore.Abstractions;
using GameCore.Assets;
using GameCore.Kernel;
using GameCore.Storage;
using GameCore.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameCore.Inputs.Tests
{
    public sealed class MenuView : TestView { }
    public sealed class DialogView : TestView { }

    /// <summary>A column of buttons that counts its clicks.</summary>
    public abstract class TestView : UIViewBase
    {
        public readonly List<Button> Buttons = new();
        public readonly List<int> Clicks = new();

        private void Awake()
        {
            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                int index = Buttons.Count;
                Buttons.Add(button);
                button.onClick.AddListener(() => Clicks.Add(index));
            }
        }
    }

    /// <summary>The real container, UI, storage and input services, ticked every frame like the bootstrapper does.</summary>
    public sealed class InputRig : MonoBehaviour
    {
        public ServiceContainer Container;
        public UIService Ui;
        public InputService Input;
        public IEventBus Events;
        public EventSystem EventSystem;
        public GameCoreInputSettings Settings;
        public InputActionAsset Actions;
        private TickRunner _ticks;
        private readonly List<GameObject> _owned = new();

        public GameObject Selected => EventSystem.currentSelectedGameObject;
        public InputAction Jump => Actions.FindAction("Player/Jump");

        /// <summary>Position on the real screen, which is small in batch mode, so everything is placed in screen fractions.</summary>
        public static Vector2 Center(Component c)
        {
            var corners = new Vector3[4];
            ((RectTransform)c.transform).GetWorldCorners(corners);
            return (corners[0] + corners[2]) / 2f;
        }

        public static InputRig Create(IStorageBackend backend = null, bool oldInputModule = false, IUITransition transition = null)
        {
            var rig = new GameObject("Rig").AddComponent<InputRig>();
            var es = new GameObject("EventSystem");
            rig._owned.Add(es);
            rig.EventSystem = es.AddComponent<EventSystem>();
            EventSystem.current = rig.EventSystem; // GameCore Debug may have made its own
            if (oldInputModule) es.AddComponent<StandaloneInputModule>();
            else es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();

            var catalog = new DictionaryUIViewCatalog();
            // Side by side on purpose: without the focus trap, "right" would leave the dialog for the menu.
            catalog.MapPrefab(rig.MakeView<MenuView>(UILayer.Screen, 0.5f, 3));
            catalog.MapPrefab(rig.MakeView<DialogView>(UILayer.Popup, 0f, 2));

            rig.Settings = ScriptableObject.CreateInstance<GameCoreInputSettings>();
            rig.Settings.Actions = rig.Actions = MakeActions();
            rig.Settings.RebindTimeoutSeconds = 0.5f;

            rig._ticks = new TickRunner();
            var c = rig.Container = new ServiceContainer(rig._ticks);
            c.RegisterInstance<IEventBus>(rig.Events = new EventBus(), ownsLifetime: true);
            c.RegisterInstance<IAssetProvider>(new ResourcesAssetProvider());
            if (backend != null)
            {
                c.Install(new StorageModuleInstaller("", StorageOptions.Default));
                c.Resolve<IStorageService>().RegisterBackend(backend);
            }
            c.Install(new UIModuleInstaller(catalog, UIRootConfig.LandscapeOverlay, transition ?? new InstantUITransition()));
            c.Install(new InputModuleInstaller(rig.Settings));
            c.InitializeAsync().GetAwaiter().GetResult();
            rig.Ui = (UIService)c.Resolve<IUIService>();
            rig.Input = (InputService)c.Resolve<IInputService>();
            return rig;
        }

        private void Update() => _ticks.Tick(Time.deltaTime, Time.unscaledDeltaTime);

        private void OnDestroy()
        {
            Container.Dispose();
            foreach (var go in _owned) if (go != null) DestroyImmediate(go);
            Destroy(Actions);
        }

        private T MakeView<T>(UILayer layer, float left, int buttons) where T : TestView
        {
            var go = new GameObject(typeof(T).Name, typeof(RectTransform));
            go.SetActive(false);
            _owned.Add(go);
            Place(go, Vector2.zero, Vector2.one);
            for (int i = 0; i < buttons; i++)
            {
                var b = new GameObject($"{typeof(T).Name} {i}", typeof(RectTransform), typeof(Image), typeof(Button));
                b.transform.SetParent(go.transform, false);
                Place(b, new Vector2(left + 0.05f, 0.8f - i * 0.3f), new Vector2(left + 0.45f, 0.95f - i * 0.3f));
            }
            var view = go.AddComponent<T>();
            typeof(UIViewBase).GetField("_layer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(view, layer);
            return view;
        }

        public static void Place(GameObject go, Vector2 min, Vector2 max)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>The default UI map plus a gameplay map whose Jump sits on the same button as Submit.</summary>
        private static InputActionAsset MakeActions() => InputActionAsset.FromJson(s_ActionsJson ??= MakeActionsJson());

        private static string s_ActionsJson; // the same binding ids for every rig, as with a real asset

        private static string MakeActionsJson()
        {
            var defaults = new DefaultInputActions();
            var asset = InputActionAsset.FromJson(defaults.asset.ToJson());
            defaults.Dispose();
            var player = asset.FindActionMap("Player");
            var jump = player.AddAction("Jump", InputActionType.Button);
            jump.AddBinding("<Gamepad>/buttonSouth");
            jump.AddBinding("<Keyboard>/space");
            var dash = player.AddAction("Dash", InputActionType.Button);
            dash.AddBinding("<Gamepad>/buttonWest");
            dash.AddBinding("<Keyboard>/leftShift");
            string json = asset.ToJson();
            DestroyImmediate(asset);
            return json;
        }
    }

    internal sealed class MemoryBackend : IStorageBackend
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public bool Supports(StorageLocation location) => true;
        public void WriteBytes(string key, byte[] data, StorageOptions options) => Files[key] = data;
        public byte[] ReadBytes(string key, StorageOptions options) => Files.TryGetValue(key, out var d) ? d : null;
        public Cysharp.Threading.Tasks.UniTask WriteBytesAsync(string key, byte[] data, StorageOptions options, System.Threading.CancellationToken ct = default)
        { WriteBytes(key, data, options); return Cysharp.Threading.Tasks.UniTask.CompletedTask; }
        public Cysharp.Threading.Tasks.UniTask<byte[]> ReadBytesAsync(string key, StorageOptions options, System.Threading.CancellationToken ct = default)
            => Cysharp.Threading.Tasks.UniTask.FromResult(ReadBytes(key, options));
        public bool Exists(string key, StorageOptions options) => Files.ContainsKey(key);
        public void Delete(string key, StorageOptions options) => Files.Remove(key);
        public void DeleteAll(StorageOptions options) => Files.Clear();
        public string[] ListKeys(StorageOptions options) => new List<string>(Files.Keys).ToArray();
        public void CleanupTempFiles(StorageOptions options) { }
    }
}
