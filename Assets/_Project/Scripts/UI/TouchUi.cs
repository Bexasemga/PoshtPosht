using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.UI
{
    /// <summary>
    /// Показывать ли экранные стик и кнопки. На ПК (нет сенсорного экрана) — нет: управляют клавиатура и мышь
    /// (плейтест 15.12: «на ПК прятать мобильный джойстик и кнопки»). Первое касание экрана включает их,
    /// аргумент <c>-touchui</c> — принудительно (снимки для мобильной версии).
    /// </summary>
    public static class TouchUi
    {
        static bool? _on;
        public static event Action Changed;

        public static bool Enabled
        {
            get
            {
                _on ??= Application.isMobilePlatform || Touchscreen.current != null
                        || Environment.GetCommandLineArgs().Contains("-touchui");
                return _on.Value;
            }
        }

        /// <summary>Звать каждый кадр из HUD: касание на ПК с сенсорным экраном включает кнопки.</summary>
        public static void Poll()
        {
            if (Enabled) return;
            var ts = Touchscreen.current;
            if (ts == null || !ts.primaryTouch.press.wasPressedThisFrame) return;
            _on = true;
            Changed?.Invoke();
        }

        static bool Contains(this string[] a, string s) => Array.IndexOf(a, s) >= 0;
    }
}
