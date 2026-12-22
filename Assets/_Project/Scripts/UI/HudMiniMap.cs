using System;
using System.Collections.Generic;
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

        RectTransform _target;
        Vector3 _targetWorld;

        /// <summary>Цель заказа: пульсирующая жёлтая метка (у края круга, если далеко). null — убрать.</summary>
        public void SetTarget(Vector3? world)
        {
            if (world == null) { if (_target) _target.gameObject.SetActive(false); return; }
            if (!_target)
            {
                var go = new GameObject("TargetMarker", typeof(RectTransform), typeof(Image));
                _target = (RectTransform)go.transform;
                _target.SetParent(map.transform, false);
                _target.sizeDelta = new Vector2(26, 26);
                _target.localEulerAngles = new Vector3(0, 0, 45); // ромб
                var img = go.GetComponent<Image>();
                img.color = new Color(1f, 0.82f, 0.15f);
                img.raycastTarget = false;
                go.AddComponent<Outline>().effectColor = new Color(0.25f, 0.12f, 0f);
            }
            _target.gameObject.SetActive(true);
            _target.SetAsLastSibling();
            _targetWorld = world.Value;
        }

        readonly List<(RectTransform rt, CanvasGroup fade, Vector3 world)> _places = new();
        public int PlacesShown { get; private set; }

        /// <summary>Место на карте. В отличие от ориентиров, к краю круга не прижимается: видно, только когда оно рядом.</summary>
        public void AddPlace(Vector3 world, GameIcon icon, Color color)
        {
            if (!map) return;
            var rt = Dot("Place_" + icon, map.transform, GameButtonArt.Flat, color, 34f);
            Dot("Ring", rt, GameButtonArt.Ring, new Color(1f, 0.93f, 0.76f, 0.9f), 34f);
            Dot("Icon", rt, GameButtonArt.Icon(icon), Color.white, 24f);
            _places.Add((rt, rt.gameObject.AddComponent<CanvasGroup>(), world));
        }

        static RectTransform Dot(string name, Transform parent, Sprite sprite, Color color, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = false;
            return rt;
        }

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
            PlacesShown = 0;
            foreach (var (icon, fade, world) in _places)
            {
                var off = (new Vector2(world.x, world.z) - p) * pxPerMeter;
                float left = radius - 14f - off.magnitude;          // сколько осталось до края круга
                if (icon.gameObject.activeSelf != left > 0f) icon.gameObject.SetActive(left > 0f);
                if (left <= 0f) continue;
                PlacesShown++;
                icon.anchoredPosition = off;
                fade.alpha = Mathf.Clamp01(left / 16f);
            }
            if (_target && _target.gameObject.activeSelf)
            {
                var off = (new Vector2(_targetWorld.x, _targetWorld.z) - p) * pxPerMeter;
                float max = radius - edgeMargin;
                if (off.magnitude > max) off = off.normalized * max;
                _target.anchoredPosition = off;
                _target.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(Time.unscaledTime * 6f));
            }
        }
    }
}
