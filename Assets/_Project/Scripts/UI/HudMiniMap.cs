using System;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Круглая мини-карта: запечённый при генерации вид сверху (север вверху), окно следует за игроком,
    /// стрелка игрока поворачивается по его курсу. Ориентиры за пределами окна прижимаются к краю круга.
    /// </summary>
    public sealed class HudMiniMap : MonoBehaviour
    {
        [Serializable]
        public struct Marker
        {
            public RectTransform icon;
            public Vector3 world;
        }

        [SerializeField] RawImage map;
        [SerializeField] RectTransform playerArrow;
        [SerializeField] Vector2 worldMin;      // мировой XZ левого нижнего угла текстуры
        [SerializeField] float worldSize = 320; // сторона квадрата карты, м
        [SerializeField] float viewMeters = 120; // диаметр видимого окна, м
        [SerializeField] float edgeMargin = 22; // отступ маркера от края круга, px (в единицах канваса)
        [SerializeField] Marker[] markers = Array.Empty<Marker>();

        Transform _player;

        public float ViewMeters => viewMeters;

        public void Init(Transform player) => _player = player;

        void LateUpdate()
        {
            if (!_player || !map) return;
            var p = new Vector2(_player.position.x, _player.position.z);
            float span = viewMeters / worldSize;
            var c = (p - worldMin) / worldSize;
            map.uvRect = new Rect(c.x - span * 0.5f, c.y - span * 0.5f, span, span);

            if (playerArrow) playerArrow.localEulerAngles = new Vector3(0, 0, -_player.eulerAngles.y);

            var rt = (RectTransform)map.transform;
            float radius = rt.rect.width * 0.5f;
            float pxPerMeter = rt.rect.width / viewMeters;
            foreach (var m in markers)
            {
                if (!m.icon) continue;
                var off = (new Vector2(m.world.x, m.world.z) - p) * pxPerMeter;
                float max = radius - edgeMargin;
                bool clamped = off.magnitude > max;
                if (clamped) off = off.normalized * max;
                m.icon.anchoredPosition = off;
                m.icon.localScale = Vector3.one * (clamped ? 0.8f : 1f);
            }
        }
    }
}
