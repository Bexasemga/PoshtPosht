using NUnit.Framework;
using Posht.EditorTools.Setup;
using UnityEditor;
using UnityEngine.InputSystem;

namespace Posht.Tests
{
    public class InputActionsTests
    {
        InputActionAsset _asset;

        [OneTimeSetUp]
        public void Load() => _asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsSetup.AssetPath);

        [Test]
        public void Asset_ExistsWithThreeSchemes()
        {
            Assert.NotNull(_asset, InputActionsSetup.AssetPath);
            Assert.NotNull(_asset.FindControlScheme("Keyboard&Mouse"));
            Assert.NotNull(_asset.FindControlScheme("Gamepad"));
            Assert.NotNull(_asset.FindControlScheme("Touch"));
        }

        [TestCase("Move"), TestCase("Walk"), TestCase("LookDelta"), TestCase("LookHold"), TestCase("LookStick"),
         TestCase("Zoom"), TestCase("Grab"), TestCase("Posht"), TestCase("Action"), TestCase("Photo")]
        public void PlayerMap_HasAction(string name)
        {
            Assert.NotNull(_asset.FindActionMap("Player")?.FindAction(name), name);
        }

        [TestCase("Move", "<Gamepad>/leftStick")]      // экранный стик
        [TestCase("Posht", "<Gamepad>/buttonWest")]    // слот КРИК (ControlSlots.PathShout)
        [TestCase("Posht", "<Keyboard>/q")]
        [TestCase("Action", "<Gamepad>/buttonSouth")]  // слот ГЛАВНАЯ — контекстная кнопка
        [TestCase("Action", "<Keyboard>/e")]
        [TestCase("Action", "<Keyboard>/space")]
        [TestCase("Grab", "<Keyboard>/g")]
        [TestCase("Photo", "<Gamepad>/select")]
        public void OnScreenControls_HaveMatchingBindings(string action, string path)
        {
            var a = _asset.FindActionMap("Player").FindAction(action);
            Assert.IsTrue(a.bindings.Count(b => b.path == path) == 1, $"{action} ← {path}");
        }
    }

    static class BindingsExt
    {
        public static int Count(this UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputBinding> arr, System.Func<InputBinding, bool> f)
        {
            int n = 0;
            foreach (var b in arr) if (f(b)) n++;
            return n;
        }
    }
}
