using UnityEngine;

namespace Posht.UI
{
    /// <summary>
    /// Одна раскладка экранных кнопок на все режимы (пешком, ишак, машина, полигон).
    /// Координаты — в эталонном экране 1920×1080 (CanvasScaler по высоте): кнопки — от правого нижнего угла,
    /// стик и стрелки — от левого нижнего. Слот = одно место и один смысл во всех режимах:
    /// ГЛАВНАЯ (контекст / подгонять / газ), КРИК (пошт / иа / гудок), ТОРМОЗ, ДОП (дрифт / взять),
    /// ВИД и ВЫЙТИ — маленькие, сверху справа. Дизайн — Docs/superpowers/specs/2026-12-13-controls-design.md.
    /// </summary>
    public static class ControlSlots
    {
        public static readonly Vector2 Main = new(-190, 190);
        public static readonly Vector2 Brake = new(-405, 140);
        public static readonly Vector2 Shout = new(-365, 335);
        public static readonly Vector2 Extra = new(-170, 405);
        public static readonly Vector2 Exit = new(-92, 560);
        public static readonly Vector2 View = new(-92, 684);

        public const float MainSize = 204, BrakeSize = 160, ShoutSize = 144, ExtraSize = 132, SmallSize = 104;

        /// <summary>Где стоит стик, пока палец не коснулся экрана.</summary>
        public static readonly Vector2 StickHome = new(236, 226);
        public const float StickSize = 256, StickRange = 92, KnobSize = 108;
        /// <summary>Зона плавающего стика — доли экрана от левого нижнего угла (не задевает панель задания и инвентарь).</summary>
        public static readonly Vector2 StickZoneMax = new(0.36f, 0.5f);

        public static readonly Vector2 ArrowLeft = new(150, 176), ArrowRight = new(362, 176);
        public const float ArrowSize = 180;

        // Пути виртуального геймпада: экранные кнопки пишут туда же, куда реальный геймпад.
        public const string PathMain = "<Gamepad>/buttonSouth";
        public const string PathShout = "<Gamepad>/buttonWest";
        public const string PathView = "<Gamepad>/buttonNorth";
        public const string PathExit = "<Gamepad>/buttonEast";
        public const string PathGas = "<Gamepad>/rightTrigger";
        public const string PathBrake = "<Gamepad>/leftTrigger";
        public const string PathGrab = "<Gamepad>/rightShoulder";
        public const string PathLeft = "<Gamepad>/dpad/left";
        public const string PathRight = "<Gamepad>/dpad/right";
        public const string PathStick = "<Gamepad>/leftStick";
    
        // ---- цвета ролей, приглушённые «базарные» (одинаковые во всех режимах): действие — бирюза изразцов,
        // крик — шафран, газ — оливково-зелёный, тормоз — гранат, подгонять — абрикос, дрифт — баклажан,
        // служебные — индиго
        public static readonly UnityEngine.Color ColAction = new(0.11f, 0.5f, 0.52f);
        public static readonly UnityEngine.Color ColShout = new(0.78f, 0.53f, 0.2f);
        public static readonly UnityEngine.Color ColUrge = new(0.8f, 0.44f, 0.2f);
        public static readonly UnityEngine.Color ColGas = new(0.3f, 0.52f, 0.3f);
        public static readonly UnityEngine.Color ColBrake = new(0.66f, 0.22f, 0.22f);
        public static readonly UnityEngine.Color ColDrift = new(0.42f, 0.26f, 0.45f);
        public static readonly UnityEngine.Color ColView = new(0.2f, 0.24f, 0.42f);
        public static readonly UnityEngine.Color ColExit = new(0.2f, 0.24f, 0.42f);
        public static readonly UnityEngine.Color ColArrow = new(0.2f, 0.24f, 0.42f);

        /// <summary>
        /// Размер шрифта, чтобы надпись влезла в кнопку шириной <paramref name="width"/>:
        /// длинные контекстные надписи («ЧУЖОЙ ИШАК», «РУКИ ЗАНЯТЫ») уменьшаются, короткие — как были.
        /// Ширина кириллицы капсом ≈ 0.70 кегля (замер по скриншоту), берём 3/4 ширины круга.
        /// </summary>
        public static int FitFontSize(string text, int baseSize, float width)
        {
            if (string.IsNullOrEmpty(text)) return baseSize;
            int fit = UnityEngine.Mathf.FloorToInt(width * 0.75f / (text.Length * 0.70f));
            return UnityEngine.Mathf.Clamp(fit, 14, baseSize);
        }
}
}
