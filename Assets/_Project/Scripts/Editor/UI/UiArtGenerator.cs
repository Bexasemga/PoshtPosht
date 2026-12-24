using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.UI
{
    /// <summary>
    /// Минималистичная графика HUD, нарисованная кодом (без сторонних ассетов): скруглённая панель (9-slice),
    /// круг, кольцо и белые иконки-силуэты (красятся цветом Image). Перезапуск перезаписывает PNG (GUID сохраняется).
    /// Рисование — через поля расстояний (SDF) со сглаживанием краёв.
    /// </summary>
    public static class UiArtGenerator
    {
        public const string Folder = "Assets/_Project/Art/UI";

        public static Sprite Get(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{Folder}/{name}.png");

        [MenuItem("Tools/Posht/Art/Generate UI Sprites")]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(Folder);
            Save("UI_Panel", 64, p => Box(p, Vector2.zero, new Vector2(1f, 1f), 0.68f), border: 24);
            Save("UI_Circle", 256, p => Circle(p, Vector2.zero, 0.98f));
            Save("UI_Ring", 256, p => Mathf.Abs(Circle(p, Vector2.zero, 0.92f)) - 0.06f);
            Save("UI_Hair", 64, p => Mathf.Abs(Box(p, Vector2.zero, new Vector2(0.965f, 0.965f), 0.645f)) - 0.022f, border: 24);     // волосяной ободок панели
            Save("UI_RingThin", 256, p => Mathf.Abs(Circle(p, Vector2.zero, 0.955f)) - 0.02f);
            Save("UI_Bar", 32, p => Box(p, Vector2.zero, new Vector2(1f, 1f), 0.95f), border: 15);

            // иконки 128 px, координаты [-1..1], y вверх
            Save("Icon_Melon", 128, p => Sub(Ellipse(p, Vector2.zero, new Vector2(0.92f, 0.66f)),
                Min(Seg(p, new Vector2(-0.45f, -0.5f), new Vector2(-0.3f, 0.5f), 0.05f), Seg(p, new Vector2(0.3f, -0.5f), new Vector2(0.45f, 0.5f), 0.05f))));
            Save("Icon_Pomegranate", 128, p => Min(Circle(p, new Vector2(0, -0.15f), 0.72f),
                Min(Box(p, new Vector2(0, 0.62f), new Vector2(0.22f, 0.16f), 0.03f), Tri(p, new Vector2(-0.3f, 0.62f), new Vector2(0.3f, 0.62f), new Vector2(0, 0.9f)))));
            Save("Icon_Sack", 128, p => Sub(Min(Box(p, new Vector2(0, -0.25f), new Vector2(0.72f, 0.62f), 0.35f),
                Min(Box(p, new Vector2(0, 0.55f), new Vector2(0.28f, 0.22f), 0.08f), Box(p, new Vector2(0, 0.32f), new Vector2(0.42f, 0.07f), 0.04f))),
                Box(p, new Vector2(0, 0.32f), new Vector2(0.5f, 0.015f), 0f)));
            Save("Icon_Backpack", 128, p =>
            {
                float body = Box(p, new Vector2(0, -0.12f), new Vector2(0.66f, 0.75f), 0.28f);
                float handle = Mathf.Max(Mathf.Abs(Circle(p, new Vector2(0, 0.62f), 0.26f)) - 0.07f, -p.y + 0.6f);
                float pocketGap = Mathf.Abs(Box(p, new Vector2(0, -0.42f), new Vector2(0.4f, 0.22f), 0.08f)) - 0.035f;
                return Sub(Min(body, handle), pocketGap);
            });
            Save("Icon_Camera", 128, p => Sub(Min(Box(p, new Vector2(0, -0.1f), new Vector2(0.9f, 0.6f), 0.16f), Box(p, new Vector2(-0.3f, 0.55f), new Vector2(0.28f, 0.14f), 0.05f)),
                Mathf.Abs(Circle(p, new Vector2(0, -0.1f), 0.36f)) - 0.08f));
            // мегафон: ручка-коробка + раструб + две звуковые дуги
            Save("Icon_Posht", 128, p =>
            {
                float box = Box(p, new Vector2(-0.62f, 0), new Vector2(0.16f, 0.24f), 0.05f);
                float horn = Mathf.Max(Mathf.Abs(p.y) - (0.2f + (p.x + 0.46f) * 0.75f), Mathf.Max(-(p.x + 0.48f), p.x - 0.12f));
                float arc1 = Mathf.Max(Mathf.Abs(Circle(p, new Vector2(-0.1f, 0), 0.42f)) - 0.06f, -(p.x - 0.22f));
                float arc2 = Mathf.Max(Mathf.Abs(Circle(p, new Vector2(-0.1f, 0), 0.78f)) - 0.06f, -(p.x - 0.4f));
                arc1 = Mathf.Max(arc1, Mathf.Abs(p.y) - 0.4f);
                arc2 = Mathf.Max(arc2, Mathf.Abs(p.y) - 0.62f);
                return Min(Min(box, horn), Min(arc1, arc2));
            });
            Save("Icon_Action", 128, p => Min(Box(p, new Vector2(0, -0.45f), new Vector2(0.75f, 0.38f), 0.12f),
                Min(Box(p, new Vector2(0, 0.25f), new Vector2(0.12f, 0.35f), 0.04f), Tri(p, new Vector2(-0.42f, 0.42f), new Vector2(0.42f, 0.42f), new Vector2(0, 0.95f)))));
            Save("Icon_Cart", 128, p => Min(Min(Box(p, new Vector2(0.1f, 0.05f), new Vector2(0.75f, 0.32f), 0.08f), Circle(p, new Vector2(0.1f, -0.55f), 0.26f)),
                Seg(p, new Vector2(-0.6f, 0.2f), new Vector2(-0.95f, 0.65f), 0.07f)));
            Save("Icon_Coin", 128, p => Sub(Circle(p, Vector2.zero, 0.92f), Mathf.Abs(Circle(p, Vector2.zero, 0.62f)) - 0.07f));
            Save("Icon_Star", 128, p => Star(p, 0.92f, 0.42f));
            Save("Icon_Arrow", 128, p => Sub(Tri(p, new Vector2(-0.65f, -0.75f), new Vector2(0.65f, -0.75f), new Vector2(0, 0.95f)), Tri(p, new Vector2(-0.7f, -0.95f), new Vector2(0.7f, -0.95f), new Vector2(0, -0.35f))));
            Save("Icon_Metro", 128, p => Min(Min(Seg(p, new Vector2(-0.6f, -0.65f), new Vector2(-0.6f, 0.65f), 0.13f), Seg(p, new Vector2(0.6f, -0.65f), new Vector2(0.6f, 0.65f), 0.13f)),
                Min(Seg(p, new Vector2(-0.6f, 0.65f), new Vector2(0, -0.1f), 0.13f), Seg(p, new Vector2(0.6f, 0.65f), new Vector2(0, -0.1f), 0.13f))));
            Save("Icon_Dome", 128, p => Min(Mathf.Max(Circle(p, new Vector2(0, -0.2f), 0.78f), -(p.y + 0.2f)), Box(p, new Vector2(0, -0.55f), new Vector2(0.85f, 0.35f), 0.04f)));
            Save("Icon_Flag", 128, p => Min(Seg(p, new Vector2(-0.55f, -0.9f), new Vector2(-0.55f, 0.85f), 0.08f), Tri(p, new Vector2(-0.5f, 0.85f), new Vector2(-0.5f, 0.05f), new Vector2(0.75f, 0.45f))));
            Save("Icon_Signal", 128, p => Min(Min(Box(p, new Vector2(-0.6f, -0.65f), new Vector2(0.14f, 0.2f), 0.04f), Box(p, new Vector2(-0.2f, -0.45f), new Vector2(0.14f, 0.4f), 0.04f)),
                Min(Box(p, new Vector2(0.2f, -0.25f), new Vector2(0.14f, 0.6f), 0.04f), Box(p, new Vector2(0.6f, -0.05f), new Vector2(0.14f, 0.8f), 0.04f))));
            Save("Icon_Sun", 128, p =>
            {
                float d = Circle(p, Vector2.zero, 0.42f);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    d = Mathf.Min(d, Seg(p, dir * 0.6f, dir * 0.88f, 0.07f));
                }
                return d;
            });
            AssetDatabase.Refresh();
        }

        // ------------------------------------------------ SDF-примитивы (отрицательно внутри)
        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ellipse(Vector2 p, Vector2 c, Vector2 r) { var q = (p - c); q = new Vector2(q.x / r.x, q.y / r.y); return (q.magnitude - 1f) * Mathf.Min(r.x, r.y); }
        static float Box(Vector2 p, Vector2 c, Vector2 half, float rad)
        {
            var q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + Vector2.one * rad;
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - rad;
        }
        static float Seg(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            var pa = p - a; var ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }
        static float Tri(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2, v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            var d = Vector2.Min(Vector2.Min(new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                                            new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }
        static float Star(Vector2 p, float r, float inner)
        {
            // звезда как пересечение/объединение треугольников-лучей: минимальная — объединение 5 лучей и центра
            float d = Circle(p, Vector2.zero, r * inner);
            for (int i = 0; i < 5; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI * 2f / 5f;
                var tip = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                float b1 = a + Mathf.PI / 5f, b2 = a - Mathf.PI / 5f;
                d = Mathf.Min(d, Tri(p, tip, new Vector2(Mathf.Cos(b1), Mathf.Sin(b1)) * r * inner, new Vector2(Mathf.Cos(b2), Mathf.Sin(b2)) * r * inner));
            }
            return d;
        }
        static float Min(float a, float b) => Mathf.Min(a, b);
        static float Sub(float a, float b) => Mathf.Max(a, -b);

        // ------------------------------------------------ растеризация и импорт
        static void Save(string name, int size, Func<Vector2, float> sdf, int border = 0)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float aa = 2f / size; // ширина сглаживания — один пиксель
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                float a = Mathf.Clamp01(0.5f - sdf(p) / aa);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            string path = $"{Folder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.spriteBorder = new Vector4(border, border, border, border);
            ti.SaveAndReimport();
        }
    }
}
