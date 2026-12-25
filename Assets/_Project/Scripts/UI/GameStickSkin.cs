using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Внешний вид стика в стиле кнопок (2026-12-25): тёмное стекло с волосяным ободком, четыре уголка и ручка
    /// цвета слоновой кости. В покое стик полупрозрачный; под пальцем проявляется, а по краю загорается дуга — куда идём. Строит визуал под <see cref="FloatingStick.Base"/> и <see cref="FloatingStick.Knob"/>.
    /// </summary>
    [RequireComponent(typeof(FloatingStick))]
    public sealed class GameStickSkin : MonoBehaviour
    {
        [SerializeField] bool autoBuild = true;
        FloatingStick _stick;
        readonly Image[] _chevrons = new Image[4];
        Image _arc; CanvasGroup _group;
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
            var seat = _stick.Base;
            _group = seat.GetComponent<CanvasGroup>(); if (!_group) _group = seat.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = Rest;
            Img("Shadow", seat, GameButtonArt.Shadow, new Color(0.01f, 0.02f, 0.05f, 0.34f), size * 1.3f, Vector2.zero);
            Img("Pad", seat, GameButtonArt.Flat, new Color(0.05f, 0.07f, 0.11f, 0.62f), size, Vector2.zero);
            Img("Gloss", seat, GameButtonArt.Gloss, new Color(1f, 1f, 1f, 0.1f), size, Vector2.zero);
            Img("Ring", seat, GameButtonArt.Ring, new Color(ivory.r, ivory.g, ivory.b, 0.7f), size, Vector2.zero);
            _arc = Img("Arc", seat, GameButtonArt.ArcRight, Color.clear, size, Vector2.zero);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * Mathf.Deg2Rad;
                _chevrons[i] = Img("Chevron" + i, seat, GameButtonArt.Icon(GameIcon.ArrowRight), Color.white, size * 0.085f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * size * 0.4f);
                _chevrons[i].rectTransform.localRotation = Quaternion.Euler(0, 0, i * 90f);
            }

            float k = _stick.Knob.sizeDelta.x > 1 ? _stick.Knob.sizeDelta.x : size * 0.42f;
            Img("Shadow", _stick.Knob, GameButtonArt.Shadow, new Color(0.01f, 0.02f, 0.05f, 0.5f), k * 1.45f, new Vector2(0, -k * 0.05f));
            Img("Fill", _stick.Knob, GameButtonArt.Flat, new Color(0.87f, 0.82f, 0.72f, 0.95f), k, Vector2.zero);
            Img("Gloss", _stick.Knob, GameButtonArt.Gloss, new Color(1f, 1f, 1f, 0.75f), k, Vector2.zero);
            Img("Ring", _stick.Knob, GameButtonArt.Ring, new Color(1f, 0.97f, 0.9f, 1f), k, Vector2.zero);
            _stick.Knob.SetAsLastSibling();
        }

        const float Rest = 0.74f;

        void Update()
        {
            if (!_built) return;
            Vector2 v = _stick.Knob.anchoredPosition / Mathf.Max(1f, _stick.Range);
            float push = Mathf.Clamp01(v.magnitude);
            _group.alpha = Mathf.MoveTowards(_group.alpha, _stick.Held || push > 0.02f ? 1f : Rest, Time.unscaledDeltaTime * 4f);
            _arc.color = new Color(0.95f, 0.8f, 0.48f, push);
            if (push > 0.02f) _arc.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            for (int i = 0; i < 4; i++)
            {
                var dir = new Vector2(Mathf.Cos(i * Mathf.PI / 2f), Mathf.Sin(i * Mathf.PI / 2f));
                _chevrons[i].color = Color.Lerp(new Color(0.96f, 0.92f, 0.83f, 0.5f), new Color(0.95f, 0.8f, 0.48f, 1f), Mathf.Clamp01(Vector2.Dot(v, dir)));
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
