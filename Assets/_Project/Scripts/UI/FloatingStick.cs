using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.OnScreen;

namespace Posht.UI
{
    /// <summary>
    /// Экранный стик «как в Genshin/PUBG»: висит на прозрачной зоне левого нижнего угла; где палец коснулся —
    /// туда переезжает кольцо, и стик считается от этой точки. Отпустил — кольцо возвращается домой.
    /// <see cref="Floating"/> = false — классический стик: кольцо стоит на месте, тянуть можно из любой точки зоны.
    /// Пишет в виртуальный геймпад (<see cref="ControlSlots.PathStick"/>) — тот же путь, что у реального стика.
    /// </summary>
    public sealed class FloatingStick : OnScreenControl, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [Tooltip("Кольцо (основание) стика — ребёнок зоны")] public RectTransform Base;
        [Tooltip("Шарик стика — ребёнок кольца")] public RectTransform Knob;
        [Tooltip("Ход шарика в эталонных пикселях (1080 по высоте)")] public float Range = ControlSlots.StickRange;
        [Tooltip("true — кольцо появляется под пальцем; false — стоит на месте")] public bool Floating = true;

        [InputControl(layout = "Vector2")]
        [SerializeField] string m_ControlPath = ControlSlots.PathStick;

        protected override string controlPathInternal
        {
            get => m_ControlPath;
            set => m_ControlPath = value;
        }

        Vector2 _home, _origin;
        int _pointer = int.MinValue;

        /// <summary>Нажат ли стик сейчас (для тестов и подсказок).</summary>
        public bool Held => _pointer != int.MinValue;

        void Awake()
        {
            if (Base) _home = Base.anchoredPosition;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (Held || !Base) return;
            _pointer = e.pointerId;
            var zone = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, e.position, e.pressEventCamera, out var local)) return;
            if (Floating)
            {
                // кольцо под палец, но целиком внутри зоны (у края экрана не обрезается)
                var r = zone.rect;
                float half = Base.rect.width * 0.5f;
                local.x = Mathf.Clamp(local.x, r.xMin + half, Mathf.Max(r.xMin + half, r.xMax - half));
                local.y = Mathf.Clamp(local.y, r.yMin + half, Mathf.Max(r.yMin + half, r.yMax - half));
                Base.localPosition = local;
            }
            _origin = Base.localPosition;
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != _pointer || !Base) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var local)) return;
            var d = Vector2.ClampMagnitude(local - _origin, Range);
            if (Knob) Knob.anchoredPosition = d;
            SendValueToControl(d / Range);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != _pointer) return;
            Release();
        }

        void Release()
        {
            _pointer = int.MinValue;
            if (Knob) Knob.anchoredPosition = Vector2.zero;
            if (Base) Base.anchoredPosition = _home;
            SendValueToControl(Vector2.zero);
        }

        protected override void OnDisable()
        {
            if (Held) Release();
            base.OnDisable();
        }
    }
}
