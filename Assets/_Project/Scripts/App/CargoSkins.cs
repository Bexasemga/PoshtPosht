using System.Collections.Generic;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.Items;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Груз на тачке — не только дыни. Девять тел груза одни и те же (физика тачки под них настроена), меняются вид, вес и характер:
    /// ящик крепкий, мешок не бьётся, посуда боится тряски. Образцы собираются один раз, дальше копии.
    /// </summary>
    public sealed class CargoSkins : StageKit
    {
        sealed class Base { public float Mass, Spill, Bruise, Jostle, Smash; public string Id; public Renderer[] Own; public GameObject Skin; }

        readonly Dictionary<CargoItem, Base> _was = new();
        readonly Dictionary<string, GameObject> _samples = new();
        Transform _store;

        public static CargoSkins Current { get; private set; }

        public static CargoSkins Install()
        {
            var s = new GameObject("[CargoSkins]").AddComponent<CargoSkins>();
            s._store = new GameObject("Samples").transform; s._store.SetParent(s.transform, false); s._store.gameObject.SetActive(false);
            return Current = s;
        }

        void OnDestroy() { if (Current == this) Current = null; }
        void LateUpdate() => PumpTextures();

        /// <summary>Одеть груз. good — товар лавки в ящике (−1 — просто ящик).</summary>
        public void Dress(CargoItem item, CargoLook look, int good = -1)
        {
            if (!_was.TryGetValue(item, out var b))
                _was[item] = b = new Base { Mass = item.Body.mass, Spill = item.spillDamage, Bruise = item.bruiseSpeed, Jostle = item.jostleDamagePerMs, Smash = item.smashSpeed, Id = item.itemId, Own = item.GetComponentsInChildren<Renderer>(true) };
            if (b.Skin) Destroy(b.Skin);
            foreach (var r in b.Own) if (r) r.enabled = look == CargoLook.Melon;
            bool melon = look == CargoLook.Melon;
            item.itemId = melon ? b.Id : look.ToString().ToLowerInvariant();
            item.smashSpeed = melon ? b.Smash : 0f;                                          // бьются только дыни: осколки у них свои
            (item.Body.mass, item.spillDamage, item.bruiseSpeed, item.jostleDamagePerMs) = look switch
            {
                CargoLook.Crate => (4.5f, 0.25f, 3.5f, 0.05f),
                CargoLook.Sack => (5.5f, 0.06f, 6f, 0.01f),
                CargoLook.Basket => (2.5f, 0.35f, 3f, 0.04f),
                CargoLook.Pottery => (3.5f, 0.6f, 2.5f, 0.12f),
                CargoLook.Silk => (2.5f, 0.3f, 6f, 0.01f),                                   // шёлку страшна только пыль
                _ => (b.Mass, b.Spill, b.Bruise, b.Jostle),
            };
            if (melon) return;
            b.Skin = Instantiate(Sample(look, good), item.transform, false);
            b.Skin.name = "Skin"; b.Skin.SetActive(true);
        }

        GameObject Sample(CargoLook look, int good)
        {
            string key = look + "." + (look == CargoLook.Crate ? good : 0);
            if (_samples.TryGetValue(key, out var g) && g) return g;
            var t = new GameObject(key).transform; t.SetParent(_store, false);
            var v = new GameObject("Visual").transform; v.SetParent(t, false); v.localPosition = Vector3.down * CargoFactory.MelonRadius;
            switch (look)
            {
                case CargoLook.Sack: Sack(v, false); v.localScale = V(0.92f, 0.72f, 0.95f); break;
                case CargoLook.Basket: Basket(v); v.localScale = Vector3.one * 0.86f; break;
                case CargoLook.Pottery: Pottery(v); break;
                case CargoLook.Silk: Silk(v); break;
                default: Crate(v, good); break;
            }
            SetLayer(t.gameObject, Posht.Core.ProjectLayers.Cargo);
            return _samples[key] = t.gameObject;
        }

        static readonly Color[] Fruit =
        {   // по порядку StallBusiness.Goods
            new(0.86f, 0.70f, 0.24f), new(0.20f, 0.46f, 0.13f), new(0.85f, 0.44f, 0.12f), new(0.62f, 0.22f, 0.07f), new(0.78f, 0.07f, 0.08f),
            new(0.93f, 0.55f, 0.32f), new(0.27f, 0.09f, 0.26f), new(0.58f, 0.06f, 0.10f), new(0.95f, 0.47f, 0.06f), new(0.52f, 0.36f, 0.20f),
        };

        static Mesh _box;
        static Mesh Box() { if (_box) return _box; var g = GameObject.CreatePrimitive(PrimitiveType.Cube); _box = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g); return _box; }

        Material Plank() => LitMat("plank", Tex(256, (x, y) => { float n = Fbm(x * 3f + 12f, y * 22f + 12f); var c = Color.Lerp(new Color(0.46f, 0.31f, 0.16f), new Color(0.80f, 0.62f, 0.38f), n); c.a = 1f; return c; }), Color.white, 0.18f);

        /// <summary>Реечный ящик 34×36 см, сверху товар горкой.</summary>
        void Crate(Transform t, int good)
        {
            const float W = 0.34f, L = 0.36f, H = 0.19f; var wood = Plank();
            void Slat(Vector3 at, Vector3 size) => Piece("Slat", Box(), wood, t, at, Quaternion.identity).transform.localScale = size;
            Slat(V(0f, 0.008f, 0f), V(W, 0.014f, L));
            for (int k = 0; k < 3; k++)
            {
                float y = 0.035f + 0.062f * k;
                foreach (float s in new[] { -1f, 1f }) { Slat(V(s * (W * 0.5f - 0.006f), y, 0f), V(0.011f, 0.046f, L)); Slat(V(0f, y, s * (L * 0.5f - 0.006f)), V(W, 0.046f, 0.011f)); }
            }
            foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f }) Slat(V(sx * (W * 0.5f - 0.022f), H * 0.5f, sz * (L * 0.5f - 0.022f)), V(0.026f, H, 0.026f));
            var h = new Heap(); int id = good < 0 ? 0 : good; bool leaf = id == 1, small = id is 2 or 3 or 4 or 6 or 9, big = id == 0;
            float r = big ? 0.066f : small ? 0.022f : leaf ? 0.05f : 0.038f, step = r * 1.75f; int n = 0;
            for (float x = -W * 0.5f + 0.03f + r * 0.7f; x < W * 0.5f - 0.03f; x += step) for (float z = -L * 0.5f + 0.03f + r * 0.7f; z < L * 0.5f - 0.03f; z += step, n++)
            {
                float up = 0.03f * (1f - (x * x + z * z) / 0.05f) + Hash(n, 3, -0.006f, 0.008f);
                var half = leaf ? V(r * 1.4f, r * 0.35f, r * 0.5f) : big ? V(r * 1.25f, r, r) : Vector3.one * r * Hash(n, 5, 0.88f, 1.08f);
                h.Add(Food.Pea, 0.5f, V(x + Hash(n, 1, -0.2f, 0.2f) * r, H - r * 0.55f + up, z + Hash(n, 2, -0.2f, 0.2f) * r), Quaternion.Euler(Hash(n, 6, -25f, 25f), Hash(n, 7, 0f, 360f), Hash(n, 8, -25f, 25f)), half, small ? 7 : 12, small ? 5 : 8, 1f, leaf ? 0.4f : 0f, leaf ? 0.3f : 0.05f, n);
            }
            Piece("Fill", h.Build("Crate_Fill" + id), LitMat("fruit" + id, null, Fruit[Mathf.Clamp(id, 0, Fruit.Length - 1)], leaf ? 0.25f : 0.5f), t, Vector3.zero, Quaternion.identity);
        }

        /// <summary>Стопка риштанских блюд и касы в соломе.</summary>
        void Pottery(Transform t)
        {
            var straw = new Heap(); for (int i = 0; i < 70; i++) { float a = i * 2.4f, k = Mathf.Sqrt(i / 70f) * 0.17f; straw.Add(Food.Straw, Hash(i, 1), V(Mathf.Sin(a) * k, 0.012f + 0.012f * Hash(i, 2), Mathf.Cos(a) * k), Quaternion.Euler(0f, Hash(i, 3, 0f, 360f), Hash(i, 4, -12f, 12f)), V(0.05f, 0.003f, 0.003f), 5, 3); }
            Piece("Straw", straw.Build("Pottery_Straw"), FoodMat(0.2f), t, Vector3.zero, Quaternion.identity, false);
            var dish = Thrown("Pottery_Dish", 0.16f, 0f, 0f, 0.07f, 0f, 0.13f, 0.014f, 0.162f, 0.030f, 0.158f, 0.034f, 0.12f, 0.020f, 0f, 0.010f);
            for (int i = 0; i < 5; i++) Piece("Dish", dish, Glaze(i % 2), t, V(0f, 0.022f + 0.022f * i, 0f), Quaternion.Euler(1.5f * (i % 2), 50f * i, 0f));
            var bowl = Thrown("Pottery_Bowl", 0f, 0f, 0f, 0.035f, 0f, 0.040f, 0.012f, 0.070f, 0.045f, 0.080f, 0.075f, 0.075f, 0.076f, 0.062f, 0.045f, 0f, 0.016f);
            for (int i = 0; i < 2; i++) Piece("Bowl", bowl, GlazeBand(i), t, V(0f, 0.142f + 0.022f * i, 0f), Quaternion.Euler(0f, 40f * i, 0f));
        }

        /// <summary>Три рулона хан-атласа.</summary>
        void Silk(Transform t)
        {
            var roll = TubeOf("Silk_Roll", k => k is < 0.02f or > 0.98f ? 0.012f : 0.062f, 24, 8, V(0f, 0f, -0.18f), V(0f, 0f, -0.06f), V(0f, 0f, 0.06f), V(0f, 0f, 0.18f));
            for (int i = 0; i < 3; i++) Piece("Roll", roll, SilkMat(i), t, i < 2 ? V(-0.065f + 0.13f * i, 0.062f, 0f) : V(0f, 0.172f, 0f), Quaternion.identity);
        }
    }
}
