using GameCore.Inputs.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameCore.Inputs.Tests
{
    public sealed class InputSetupTests
    {
        [Test]
        public void Missing_menu_actions_are_added_and_the_rest_is_kept()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.AddActionMap("Player").AddAction("Jump", binding: "<Keyboard>/space");
            asset.AddActionMap("UI").AddAction("Submit", binding: "<Keyboard>/f");
            CollectionAssert.AreEqual(new[] { "Navigate", "Cancel" }, InputSetup.MissingUiActions(asset));

            InputSetup.AddMissingUiActions(asset);
            var saved = InputActionAsset.FromJson(asset.ToJson()); // what ends up in the file

            Assert.IsEmpty(InputSetup.MissingUiActions(saved));
            Assert.IsNotNull(saved.FindAction("Player/Jump"));
            Assert.AreEqual(1, saved.FindAction("UI/Submit").bindings.Count);
            Assert.AreEqual("<Keyboard>/f", saved.FindAction("UI/Submit").bindings[0].path);
            var defaults = new DefaultInputActions().asset;
            var expected = defaults.FindAction("UI/Navigate").bindings;
            var actual = saved.FindAction("UI/Navigate").bindings;
            Assert.AreEqual(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i].path, actual[i].path);
                Assert.AreEqual(expected[i].isComposite, actual[i].isComposite);
                Assert.AreEqual(expected[i].isPartOfComposite, actual[i].isPartOfComposite);
            }
            Object.DestroyImmediate(defaults);
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(saved);
        }

        [Test]
        public void Active_input_handling_can_be_read() => Assert.That(InputSetup.ActiveInputHandling, Is.InRange(0, 2));
    }
}
