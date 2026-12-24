using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Единый вид панелей и кнопок: тёмный лак, двойная золотая линия, звезда-гирих в углах; кнопка — скруглённая плитка с бликом глазури.
    /// Спрайты рисуются кодом один раз (9-slice), внешних картинок нет.
    /// </summary>
    public static class UiSkin
    {
        public static readonly Color Gold = new(0.93f, 0.74f, 0.36f), Ink = new(0.07f, 0.075f, 0.10f, 0.93f), Cream = new(0.97f, 0.93f, 0.84f),
            Teal = new(0.12f, 0.45f, 0.48f), Leaf = new(0.24f, 0.52f, 0.32f), Brick = new(0.68f, 0.29f, 0.2f), Blue = new(0.18f, 0.36f, 0.6f);

        static Sprite _panel, _button, _coin, _round;
        static Texture2D _girih;

        public static Sprite Panel => _panel ? _panel : _panel = MakePanel();
        public static Sprite Button => _button ? _button : _button = MakeButton();
        public static Sprite Coin => _coin ? _coin : _coin = MakeCoin();
        public static Texture2D Girih => _girih ? _girih : _girih = MakeGirih();

        public static void DressPanel(Image i) { i.sprite = Panel; i.type = Image.Type.Sliced; i.color = Color.white; i.pixelsPerUnitMultiplier = 1.6f; }
        public static void DressButton(Image i, Color c) { i.sprite = Button; i.type = Image.Type.Sliced; i.color = c; i.pixelsPerUnitMultiplier = 1.8f; }

        static Sprite _chip, _chipGold;
        /// <summary>Плашка игрового экрана: тёмное стекло с волосяным ободком (как у кнопок).</summary>
        public static Sprite Chip => _chip ? _chip : _chip = MakeChip(new Color(0.09f, 0.115f, 0.165f, 0.82f), new Color(0.045f, 0.06f, 0.095f, 0.82f), new Color(0.96f, 0.92f, 0.83f, 0.42f));
        /// <summary>Плашка, на которую надо нажать сейчас: золотая глазурь.</summary>
        public static Sprite ChipGold => _chipGold ? _chipGold : _chipGold = MakeChip(new Color(0.99f, 0.84f, 0.5f, 0.97f), new Color(0.88f, 0.65f, 0.27f, 0.97f), new Color(1f, 0.96f, 0.82f, 0.9f));
        public static void DressChip(Image i, float height, bool gold = false) { i.sprite = gold ? ChipGold : Chip; i.type = Image.Type.Sliced; i.color = Color.white; i.pixelsPerUnitMultiplier = 92f / height; }

        static Sprite MakeChip(Color top, Color bottom, Color edge) => Bake(96, 47, (x, y) =>
        {
            float d = RoundBox(x, y, 46, 46, 34);
            var c = Color.Lerp(bottom, top, Mathf.InverseLerp(-46, 46, y)); c.a *= AA(d);
            float line = AA(Mathf.Abs(d + 1.6f) - 0.9f) * edge.a * Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(-46, 46, y));
            var o = Color.Lerp(c, new Color(edge.r, edge.g, edge.b, 1f), line); o.a = Mathf.Max(c.a, line);
            return o;
        });

        static float RoundBox(float x, float y, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        /// <summary>Восьмиконечная звезда (два квадрата), расстояние со знаком.</summary>
        static float Star(float x, float y, float r)
        {
            float a = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
            float b = (Mathf.Abs(x) + Mathf.Abs(y)) * 0.7071f;
            return Mathf.Min(a, b) - r;
        }

        static Sprite Bake(int n, int border, System.Func<float, float, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = f(x + 0.5f - n / 2f, y + 0.5f - n / 2f);
            t.SetPixels(px); t.Apply();
            var s = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * border);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        static float AA(float d) => Mathf.Clamp01(0.5f - d);
        static Color Over(Color a, Color b, float k) { k *= b.a; var c = Color.Lerp(a, new Color(b.r, b.g, b.b, 1), k); c.a = Mathf.Max(a.a, k); return c; }

        static Sprite MakePanel() => Bake(192, 72, (x, y) =>
        {
            float d = RoundBox(x, y, 94, 94, 26);
            var ink = Color.Lerp(Ink, new Color(0.10f, 0.12f, 0.17f, 0.97f), Mathf.InverseLerp(-96, 96, y));
            var c = new Color(ink.r, ink.g, ink.b, ink.a * AA(d));
            c = Over(c, Gold, AA(Mathf.Abs(d + 6f) - 1.6f));
            c = Over(c, new Color(Gold.r, Gold.g, Gold.b, 0.45f), AA(Mathf.Abs(d + 12f) - 0.7f));
            float sx = Mathf.Abs(x) - 68, sy = Mathf.Abs(y) - 68;                       // звезда в каждом углу
            float st = Star(sx, sy, 8.5f);
            c = Over(c, Gold, AA(Mathf.Abs(st) - 1.1f));
            c = Over(c, Teal, AA(st + 3.5f));
            return c;
        });

        static Sprite MakeButton() => Bake(128, 44, (x, y) =>
        {
            float d = RoundBox(x, y, 62, 62, 24);
            float k = 0.82f + 0.18f * Mathf.InverseLerp(-64, 64, y) + (y > 10 ? 0.08f : 0f) * Mathf.Clamp01(-(d + 8) * 0.4f);
            var c = new Color(k, k, k, AA(d));
            c = Over(c, new Color(1, 0.96f, 0.84f, 0.75f), AA(Mathf.Abs(d + 5f) - 1.1f));
            return c;
        });

        static Sprite MakeCoin() => Bake(96, 0, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y), k = 0.8f + 0.25f * Mathf.InverseLerp(-46, 46, y - x * 0.4f);
            var c = new Color(0.98f * k, 0.76f * k, 0.28f * k, AA(r - 45));
            c = Over(c, new Color(0.62f, 0.42f, 0.10f), AA(Mathf.Abs(r - 37) - 1.6f));
            c = Over(c, new Color(0.62f, 0.42f, 0.10f), AA(Mathf.Abs(Star(x, y, 18)) - 1.8f));
            return c;
        });

        static Sprite _frame, _plate, _star, _fade, _fadeUp;
        /// <summary>Рамка меню: прозрачный тёмный лак, тонкая золотая линия, утолщённые уголки со звёздочкой.</summary>
        public static Sprite Frame => _frame ? _frame : _frame = Bake(128, 40, (x, y) =>
        {
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y), d = Mathf.Max(ax, ay) - 58f;
            var c = new Color(0.05f, 0.065f, 0.10f, 0.86f * AA(d));
            c = Over(c, new Color(Gold.r, Gold.g, Gold.b, 0.55f), AA(Mathf.Abs(d) - 0.7f));
            bool corner = ax > 34f && ay > 34f;
            if (corner) c = Over(c, Gold, AA(Mathf.Abs(d) - 1.9f));
            c = Over(c, Gold, AA(Star(ax - 57f, ay - 57f, 4.2f)));
            return c;
        });

        /// <summary>Плашка выбранного пункта: светлая глазурь с двойной каймой.</summary>
        public static Sprite Plate => _plate ? _plate : _plate = Bake(96, 24, (x, y) =>
        {
            float d = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) - 46f;
            float k = 0.94f + 0.06f * Mathf.InverseLerp(-46f, 46f, y);
            var c = new Color(Cream.r * k, Cream.g * k, Cream.b * k, AA(d));
            c = Over(c, new Color(0.72f, 0.5f, 0.16f), AA(Mathf.Abs(d + 1.5f) - 1.5f));
            c = Over(c, new Color(Teal.r, Teal.g, Teal.b, 0.8f), AA(Mathf.Abs(d + 6f) - 0.7f));
            return c;
        });

        /// <summary>Восьмиконечная звезда — метка выбранного.</summary>
        public static Sprite StarMark => _star ? _star : _star = Bake(64, 0, (x, y) =>
        {
            float s = Star(x, y, 19f);
            var c = new Color(1, 1, 1, AA(Mathf.Abs(s) - 2f));
            c.a = Mathf.Max(c.a, AA(Star(x, y, 9f)));
            return c;
        });

        /// <summary>Мягкая тень: слева плотно, вправо сходит на нет.</summary>
        public static Sprite Fade => _fade ? _fade : _fade = Gradient(256, 1);
        /// <summary>То же снизу вверх.</summary>
        public static Sprite FadeUp => _fadeUp ? _fadeUp : _fadeUp = Gradient(1, 256);

        static Sprite Gradient(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            int n = Mathf.Max(w, h);
            for (int i = 0; i < n; i++) { float k = 1f - i / (n - 1f); t.SetPixel(w > 1 ? i : 0, w > 1 ? 0 : i, new Color(1, 1, 1, k * k * (3f - 2f * k))); }
            t.Apply();
            var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f)); s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        /// <summary>Бесшовный узор «звезда и крест» — фон меню.</summary>
        static Texture2D MakeGirih()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float a = x + 0.5f - n / 2f, b = y + 0.5f - n / 2f;
                float s1 = Mathf.Abs(Star(a, b, 74)), s2 = Mathf.Abs(Star(Mathf.Abs(a) - 128, Mathf.Abs(b) - 128, 74)), s3 = Mathf.Abs(Star(a, b, 34));
                float line = Mathf.Max(AA(s1 - 2.2f), Mathf.Max(AA(s2 - 2.2f), AA(s3 - 1.4f)));
                px[y * n + x] = new Color(1, 1, 1, line);
            }
            t.SetPixels(px); t.Apply(true);
            return t;
        }
    }
}
