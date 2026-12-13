using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Внешний вид стика в стиле кнопок (2026-12-13): еле заметная площадка, тонкое светлое кольцо,
    /// бледная звезда-гирих и четыре точки, которые золотятся в сторону отклонения; ручка — светлый диск
    /// с золотым кольцом. Строит визуал под <see cref="FloatingStick.Base"/> и <see cref="FloatingStick.Knob"/>.
    /// </summary>
    [RequireComponent(typeof(FloatingStick))]
    public sealed class GameStickSkin : MonoBehaviour
    {
        [SerializeField] bool autoBuild = true;
        FloatingStick _stick;
        readonly Image[] _chevrons = new Image[4];
        bool _built;

        void Awake() { if (autoBuild) Build(); }

        public void Build()
        {
            if (_built) return;
            _stick = GetComponent<FloatingStick>();
            if (!_stick.Base || !_stick.Knob) return;
            _built = true;
            // старые картинки (если префаб собран до смены стиля) — прячем
            foreach (var img in _stick.Base.GetComponentsInChildren<Image>(true)) if (img.transform != _stick.Knob && !img.transform.IsChildOf(_stick.Knob)) img.enabled = false;
            foreach (var img in _stick.Knob.GetComponentsInChildren<Image>(true)) img.enabled = false;

            float size = _stick.Base.rect.width > 1 ? _stick.Base.rect.width : _stick.Base.sizeDelta.x;
            var ivory = new Color(0.96f, 0.92f, 0.83f);
            Img("Pad", _stick.Base, GameButtonArt.Flat, new Color(0.07f, 0.07f, 0.12f, 0.22f), size, Vector2.zero).transform.SetSiblingIndex(0);
            Img("Ring", _stick.Base, GameButtonArt.Ring, new Color(ivory.r, ivory.g, ivory.b, 0.55f), size, Vector2.zero).transform.SetSiblingIndex(1);
            Img("Star", _stick.Base, GameButtonArt.Star, new Color(0.86f, 0.7f, 0.36f, 0.35f), size * 0.7f, Vector2.zero).transform.SetSiblingIndex(2);
            float r = size * 0.42f;
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f;
                var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                var c = Img("Dot" + i, _stick.Base, GameButtonArt.Flat, new Color(ivory.r, ivory.g, ivory.b, 0.5f), size * 0.035f, dir * r);
                c.transform.SetSiblingIndex(3 + i);
                _chevrons[i] = c;
            }

            float k = _stick.Knob.sizeDelta.x > 1 ? _stick.Knob.sizeDelta.x : size * 0.46f;
            Img("Fill", _stick.Knob, GameButtonArt.Flat, new Color(ivory.r, ivory.g, ivory.b, 0.85f), k * 0.8f, Vector2.zero);
            Img("Ring", _stick.Knob, GameButtonArt.Ring, new Color(0.86f, 0.7f, 0.36f, 0.9f), k, Vector2.zero);
            _stick.Knob.SetAsLastSibling();
        }

        void Update()
        {
            if (!_built) return;
            Vector2 v = _stick.Knob.anchoredPosition / Mathf.Max(1f, _stick.Range);
            for (int i = 0; i < 4; i++)
            {
                var dir = new Vector2(Mathf.Cos(i * Mathf.PI / 2f), Mathf.Sin(i * Mathf.PI / 2f));
                float lit = Mathf.Clamp01(Vector2.Dot(v, dir));
                _chevrons[i].color = Color.Lerp(new Color(0.96f, 0.92f, 0.83f, 0.5f), new Color(0.86f, 0.7f, 0.36f, 1f), lit);
            }
        }

        static Image Img(string name, Transform parent, Sprite sprite, Color c, float size, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = Vector2.one * size;
            r.anchoredPosition = pos;
            var img = go.GetComponent<Image>();
            img.sprite = sprite; img.color = c; img.raycastTarget = false;
            return img;
        }
    }
}
