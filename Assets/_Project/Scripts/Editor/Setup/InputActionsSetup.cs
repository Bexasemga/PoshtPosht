using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.EditorTools.Setup
{
    /// <summary>
    /// Генерирует ассет действий ввода PoshtInput.inputactions (схемы Keyboard&amp;Mouse, Gamepad, Touch)
    /// и делает его project-wide. Мобильные экранные контролы эмулируют геймпад (OnScreenStick/Button).
    /// </summary>
    public static class InputActionsSetup
    {
        public const string AssetPath = "Assets/_Project/Data/Input/PoshtInput.inputactions";
        const string TemplateAsset = "Assets/InputSystem_Actions.inputactions";
        const string KBM = "Keyboard&Mouse", Pad = "Gamepad", Touch = "Touch";

        [MenuItem("Tools/Posht/Setup/Generate Input Actions")]
        public static InputActionAsset Generate()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "PoshtInput";
            asset.AddControlScheme(KBM).WithRequiredDevice("<Keyboard>").WithRequiredDevice("<Mouse>");
            asset.AddControlScheme(Pad).WithRequiredDevice("<Gamepad>");
            asset.AddControlScheme(Touch).WithRequiredDevice("<Touchscreen>");

            var map = asset.AddActionMap("Player");

            var move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w", KBM).With("Down", "<Keyboard>/s", KBM)
                .With("Left", "<Keyboard>/a", KBM).With("Right", "<Keyboard>/d", KBM);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow", KBM).With("Down", "<Keyboard>/downArrow", KBM)
                .With("Left", "<Keyboard>/leftArrow", KBM).With("Right", "<Keyboard>/rightArrow", KBM);
            move.AddBinding("<Gamepad>/leftStick", groups: Pad + ";" + Touch); // экранный стик = виртуальный геймпад

            map.AddAction("Walk", InputActionType.Button, "<Keyboard>/leftCtrl", groups: KBM);

            // Обзор: мышь (дельта, только с зажатой ПКМ) и правый стик (скорость) — раздельно, у них разный масштаб.
            map.AddAction("LookDelta", InputActionType.Value, "<Mouse>/delta", groups: KBM, expectedControlLayout: "Vector2");
            map.AddAction("LookHold", InputActionType.Button, "<Mouse>/rightButton", groups: KBM);
            map.AddAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", groups: Pad, expectedControlLayout: "Vector2");
            map.AddAction("Zoom", InputActionType.Value, "<Mouse>/scroll/y", groups: KBM, expectedControlLayout: "Axis");

            // Слоты общие со всеми режимами (Posht.UI.ControlSlots): ГЛАВНАЯ = South, КРИК = West.
            // Action — контекстная ГЛАВНАЯ (взять / положить / тачка / сесть): E, Пробел и F по старой памяти.
            AddButton(map, "Action", "<Gamepad>/buttonSouth", "<Keyboard>/e", "<Keyboard>/space", "<Keyboard>/f");
            AddButton(map, "Posht", "<Gamepad>/buttonWest", "<Keyboard>/q");
            AddButton(map, "Grab", null, "<Keyboard>/g");          // тачка напрямую (кнопки на экране нет — её делает ГЛАВНАЯ)
            AddButton(map, "Photo", "<Gamepad>/select", "<Keyboard>/p");

            Generators.GreyboxPalette.EnsureFolder(Path.GetDirectoryName(AssetPath).Replace('\\', '/'));
            File.WriteAllText(AssetPath, asset.ToJson());
            Object.DestroyImmediate(asset);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
            var imported = AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetPath);

            // Делаем наш ассет project-wide и убираем шаблонный
            EditorBuildSettings.AddConfigObject("com.unity.input.settings.actions", imported, true);
            if (File.Exists(TemplateAsset)) AssetDatabase.DeleteAsset(TemplateAsset);

            Debug.Log($"[InputActionsSetup] Generated {AssetPath}");
            return imported;
        }

        static void AddButton(InputActionMap map, string name, string pad, params string[] keys)
        {
            var a = map.AddAction(name, InputActionType.Button);
            foreach (var key in keys) a.AddBinding(key, groups: KBM);
            if (pad != null) a.AddBinding(pad, groups: Pad + ";" + Touch);
        }
    }
}
