using System.Collections.Generic;
using UnityEngine;
using Thing = Posht.App.PersonaTable.Thing;

namespace Posht.App
{
    /// <summary>Вещи из поручений и памятные подарки — крупным планом, формами из мастерской.</summary>
    public sealed partial class Personas
    {
        Material Burlap() => LitMat("burlap", Tex(512, (x, y) =>
        {
            float a = 0.5f + 0.5f * Mathf.Sin(x * 300f), b = 0.5f + 0.5f * Mathf.Sin(y * 300f), n = Fbm(x * 6f + 40f, y * 6f + 40f), f = Fbm(x * 50f + 90f, y * 8f + 90f);
            var c = Color.Lerp(new Color(0.40f, 0.28f, 0.15f), new Color(0.80f, 0.65f, 0.42f), 0.25f + 0.45f * Mathf.Max(a, b) + 0.5f * (n - 0.5f) + 0.3f * (f - 0.5f)); c.a = 1f; return c;
        }), Color.white, 0.10f);

        Material Forged() { var m = LitMat("forged", null, new Color(0.10f, 0.095f, 0.095f), 0.52f); m.SetFloat("_Metallic", 0.8f); return m; }

        /// <summary>Вещь с центром в начале координат, дном на −радиус капсулы груза.</summary>
        void Make(Thing thing, Transform root)
        {
            var t = new GameObject("Visual").transform; t.SetParent(root, false); t.localPosition = Vector3.down * Posht.Gameplay.Items.CargoFactory.MelonRadius;
            switch (thing)
            {
                case Thing.Flour: case Thing.Coal: Sack(t, thing == Thing.Coal); break;
                case Thing.Basket: Basket(t); break;
                case Thing.Teapot: Teapot(t, Vector3.zero, 40f, 1.55f, GlazeBand(0), GlazeBand(1)); break;
                case Thing.Hook:
                    Piece("HookRod", TubeOf("Quest_Hook", k => k > 0.93f ? 0.003f : 0.0075f, 12, 16, V(-0.40f, 0.05f, 0f), V(0f, 0.05f, 0f), V(0.30f, 0.05f, 0f), V(0.38f, 0.075f, 0f), V(0.37f, 0.135f, 0f), V(0.31f, 0.13f, 0f)), Forged(), t, Vector3.zero, Quaternion.identity);
                    Piece("HookGrip", TubeOf("Quest_Grip", k => 0.017f + 0.004f * Mathf.Sin(k * Mathf.PI * 3f), 16, 10, V(-0.44f, 0.05f, 0f), V(-0.30f, 0.05f, 0f), V(-0.16f, 0.05f, 0f)), Walnut(), t, Vector3.zero, Quaternion.identity); break;
                case Thing.Shoes: Shoes(t); break;
                case Thing.Lantern: ForgedLantern(t, Vector3.zero, 0.85f); break;
                case Thing.Bundle: Bundle(t); break;
            }
        }

        void Sack(Transform t, bool coal)
        {
            var body = Thrown("Quest_Sack", 0f, 0f, 0f, 0.13f, 0f, 0.185f, 0.035f, 0.205f, 0.12f, 0.190f, 0.24f, 0.150f, 0.345f, coal ? 0.140f : 0.062f, coal ? 0.40f : 0.405f, coal ? 0.158f : 0.050f, coal ? 0.42f : 0.425f, coal ? 0.150f : 0.098f, coal ? 0.40f : 0.485f, coal ? 0.12f : 0.080f, coal ? 0.36f : 0.480f, 0.02f, coal ? 0.34f : 0.43f);
            var v = body.vertices; for (int i = 0; i < v.Length; i++) { float a = Mathf.Atan2(v[i].x, v[i].z), k = 1f + 0.10f * (Fbm(Mathf.Sin(a) * 2f + 20f, Mathf.Cos(a) * 2f + v[i].y * 7f + 20f) - 0.5f) + (v[i].y > 0.33f ? 0.07f * Mathf.Sin(a * 15f) : 0f); v[i].x *= k; v[i].z *= k * 0.86f; }
            body.vertices = v; body.RecalculateNormals(); Piece("SackBody", body, Burlap(), t, Vector3.zero, Quaternion.identity);
            if (coal)
            {
                var h = new Heap(); for (int i = 0; i < 46; i++) { float a = i * 2.4f, k = Mathf.Sqrt(i / 46f) * 0.125f; h.Add(Food.Pepper, 0.15f + 0.5f * Hash(i, 1), V(Mathf.Sin(a) * k, 0.40f + 0.05f * (1f - k / 0.125f), Mathf.Cos(a) * k * 0.86f), Quaternion.Euler(Hash(i, 2, 0f, 360f), Hash(i, 3, 0f, 360f), 0f), Vector3.one * Hash(i, 4, 0.020f, 0.036f), 9, 6, 0.5f, 0f, 0.4f, i); }
                Piece("SackCoal", h.Build("Quest_Coal"), FoodMat(0.5f), t, Vector3.zero, Quaternion.identity);
            }
            else
            {
                var ring = new List<Vector3>(); for (int i = 0; i <= 30; i++) { float a = i * Mathf.PI * 4f / 30f; ring.Add(V(Mathf.Sin(a) * 0.056f, 0.418f + 0.010f * i / 30f, Mathf.Cos(a) * 0.050f)); } ring.Add(V(0.10f, 0.37f, 0.07f));
                Piece("SackTie", TubeOf("Quest_Tie", k => 0.0055f, 8, 2, ring.ToArray()), LitMat("rope", null, new Color(0.62f, 0.12f, 0.10f), 0.15f), t, Vector3.zero, Quaternion.identity);
            }
        }

        void Basket(Transform t)
        {
            var weave = LitMat("basket", Tex(512, (x, y) => { float u = (x * 0.5f + 0.5f) * 44f, v = (y * 0.5f + 0.5f) * 14f; bool o = ((Mathf.FloorToInt(u) + Mathf.FloorToInt(v)) & 1) == 0; float r = Mathf.Sin(Mathf.Repeat(o ? v : u, 1f) * Mathf.PI); var c = Color.Lerp(new Color(0.24f, 0.13f, 0.05f), new Color(0.78f, 0.55f, 0.27f), r * (o ? 1f : 0.8f)) * (0.85f + 0.3f * Fbm(x * 9f + 30f, y * 9f + 30f)); c.a = 1f; return c; }), Color.white, 0.2f);
            Piece("BasketBody", Thrown("Quest_Basket", 0f, 0f, 0f, 0.15f, 0f, 0.165f, 0.01f, 0.195f, 0.07f, 0.215f, 0.13f, 0.222f, 0.142f, 0.212f, 0.146f, 0.200f, 0.13f, 0.180f, 0.07f, 0.15f, 0.02f, 0f, 0.015f), weave, t, Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 6; i++) { float a = i * 1.05f; Bread(t, V(Mathf.Sin(a) * 0.075f, 0.075f + 0.022f * i, Mathf.Cos(a) * 0.065f), Quaternion.Euler(16f * Mathf.Cos(a), 60f * i, 16f * Mathf.Sin(a)), i, 0.92f); }
            var cloth = Mound("Quest_Napkin", 0.19f, (k, a) => 0.012f + 0.012f * Mathf.Sin(a * 8f) * k * k - 0.05f * k * k * k, 96, 18);
            Piece("Napkin", cloth, SilkMat(1), t, V(-0.10f, 0.150f, -0.09f), Quaternion.Euler(20f, 0f, 24f)).transform.localScale = V(0.62f, 1f, 0.62f);
        }

        void Shoes(Transform t)
        {
            var arc = new List<Vector3>(); for (int i = 0; i <= 12; i++) { float a = Mathf.Lerp(-140f, 140f, i / 12f) * Mathf.Deg2Rad; arc.Add(V(Mathf.Sin(a) * 0.062f, 0f, Mathf.Cos(a) * 0.075f)); }
            var shoe = TubeOf("Quest_Shoe", k => 0.0125f + 0.003f * Mathf.Sin(k * Mathf.PI), 14, 5, arc.ToArray()); var v = shoe.vertices; for (int i = 0; i < v.Length; i++) v[i].y *= 0.45f; shoe.vertices = v; shoe.RecalculateNormals(); shoe.RecalculateBounds();
            for (int i = 0; i < 7; i++) Piece("Shoe", shoe, Forged(), t, V(-0.15f + 0.15f * ((i + i / 6) % 3), 0.007f + 0.0125f * (i / 3), 0.004f * (i / 3)), Quaternion.Euler(0f, 180f + 14f * (i % 3 - 1) + 11f * (i / 3), 0f));
        }

        /// <summary>Кованый фонарь: восемь прутьев, тёплое стекло, шатёр с кольцом.</summary>
        void ForgedLantern(Transform parent, Vector3 at, float scale)
        {
            var r = new GameObject("Film_Lantern").transform; r.SetParent(parent, false); r.localPosition = at; r.localScale = Vector3.one * scale; var iron = Forged();
            Piece("LBase", Thrown("Quest_LBase", 0f, 0f, 0f, 0.085f, 0f, 0.090f, 0.012f, 0.072f, 0.028f, 0.076f, 0.040f, 0f, 0.042f), iron, r, Vector3.zero, Quaternion.identity);
            Piece("LGlass", Thrown("Quest_LGlass", 0f, 0.050f, 0.040f, 0.066f, 0.075f, 0.070f, 0.130f, 0.060f, 0.190f, 0.044f, 0.215f), LitMat("lglow", null, new Color(1f, 0.74f, 0.36f), 0.85f, new Color(2.6f, 1.35f, 0.42f)), r, Vector3.zero, Quaternion.identity, false);
            Piece("LRoof", Thrown("Quest_LRoof", 0f, 0f, 0.212f, 0.088f, 0.212f, 0.094f, 0.220f, 0.060f, 0.250f, 0.022f, 0.292f, 0.016f, 0.305f, 0.020f, 0.314f, 0.010f, 0.326f, 0f, 0.330f), iron, r, Vector3.zero, Quaternion.identity);
            var bar = TubeOf("Quest_LBar", k => 0.0042f, 8, 8, V(0.078f, 0.036f, 0f), V(0.090f, 0.090f, 0f), V(0.088f, 0.160f, 0f), V(0.080f, 0.216f, 0f)); for (int i = 0; i < 8; i++) Piece("LBar", bar, iron, r, Vector3.zero, Quaternion.Euler(0f, 45f * i, 0f));
            var ring = new List<Vector3>(); for (int i = 0; i <= 16; i++) { float a = i * Mathf.PI / 8f; ring.Add(V(Mathf.Sin(a) * 0.028f, 0.356f + Mathf.Cos(a) * 0.028f, 0f)); } Piece("LRing", TubeOf("Quest_LRing", k => 0.0046f, 8, 2, ring.ToArray()), iron, r, Vector3.zero, Quaternion.identity);
        }

        void Bundle(Transform t)
        {
            var m = Thrown("Quest_Bundle", 0f, 0f, 0f, 0.13f, 0f, 0.19f, 0.03f, 0.21f, 0.10f, 0.18f, 0.18f, 0.10f, 0.235f, 0.040f, 0.262f, 0.036f, 0.280f, 0.060f, 0.305f, 0.030f, 0.300f, 0f, 0.29f); var v = m.vertices; var uv = m.uv;
            for (int i = 0; i < v.Length; i++) { float a = Mathf.Atan2(v[i].x, v[i].z), up = Mathf.InverseLerp(0.08f, 0.26f, v[i].y), k = 1f + 0.085f * up * Mathf.Sin(a * 11f + 1.3f * Mathf.Sin(a * 3f)); v[i].x *= k; v[i].z *= k; uv[i] = new Vector2(v[i].x * 2.6f + 0.5f, v[i].z * 2.6f + v[i].y * 1.8f); }
            m.vertices = v; m.uv = uv; m.RecalculateNormals(); m.RecalculateTangents(); Piece("BundleBody", m, SilkMat(2), t, Vector3.zero, Quaternion.identity);
            for (int s = -1; s <= 1; s += 2) for (int j = 0; j < 2; j++)
            {   // уши узла: мягкие лепестки шёлка
                var ear = Mound("Quest_Ear", 0.085f, (k, a) => 0.020f * (1f - k * k) + 0.012f * Mathf.Sin(a * 3f) * k, 48, 12);
                foreach (float back in new[] { 0f, 180f }) Piece("Ear", ear, SilkMat(2), t, V(s * 0.075f, 0.295f + 0.02f * j, (j - 0.5f) * 0.05f), Quaternion.Euler(back, 0f, 0f) * Quaternion.Euler(20f * (j * 2 - 1), 30f * j, s * -52f)).transform.localScale = V(1f, 1f, 0.62f);
            }
        }

        // ---------------------------------------------------------------- звезда над головой

        Mesh _starMesh;
        Mesh StarMesh()
        {
            if (_starMesh) return _starMesh;
            var v = new List<Vector3>(); var t = new List<int>(); const int N = 16;
            for (int side = -1; side <= 1; side += 2) for (int i = 0; i < N; i++)
            {   // грани от вершины к ободу: каждая своя, чтобы блестели
                float A(int k) => k * Mathf.PI * 2f / N; Vector3 E(int k) { float r = k % 2 == 0 ? 0.13f : 0.082f; return V(Mathf.Sin(A(k)) * r, Mathf.Cos(A(k)) * r, 0f); }
                int b = v.Count; v.Add(V(0f, 0f, side * 0.045f)); v.Add(E(i)); v.Add(E(i + 1)); if (side > 0) t.AddRange(new[] { b, b + 2, b + 1 }); else t.AddRange(new[] { b, b + 1, b + 2 });
            }
            var m = new Mesh { name = "Quest_Star" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return _starMesh = m;
        }

        void Star(Who w, float dt)
        {
            bool on = w.Done < w.P.Steps.Length && (_busy == null || _busy == w && _cooked) && !Talking && !(_cook && _cook.Playing) && w.Actor.gameObject.activeInHierarchy && (_cam.transform.position - w.Actor.position).sqrMagnitude < 45f * 45f;
            if (!w.Star)
            {
                if (!on) return;
                var gold = LitMat("stargold", null, new Color(1f, 0.74f, 0.22f), 0.82f, new Color(0.62f, 0.36f, 0.06f)); gold.SetFloat("_Metallic", 0.9f);
                w.Star = Piece("Star", StarMesh(), gold, transform, Vector3.zero, Quaternion.identity, false).transform;
            }
            if (w.Star.gameObject.activeSelf != on) w.Star.gameObject.SetActive(on); if (!on) return;
            var face = w.Actor.GetComponentInChildren<Posht.Gameplay.NPC.FaceAnimator>(); var head = face && face.Head ? face.Head.position : w.Actor.position + Vector3.up * 1.6f;
            w.Star.position = head + Vector3.up * (0.62f + 0.04f * Mathf.Sin(Time.time * 2.2f)); w.Star.rotation = Quaternion.Euler(0f, Time.time * 70f, 0f);
        }

        // ---------------------------------------------------------------- подарки

        GameObject Gift(Who w)
        {
            var root = new GameObject("Gift_" + w.P.Id).transform; root.SetParent(transform, false);
            if (w.P.Id == "smith")
            {   // два кованых столба с фонарями по сторонам кузницы
                var iron = Forged();
                foreach (float s in new[] { -1f, 1f })
                {
                    var p = w.Gift + Quaternion.Euler(0f, w.GiftYaw, 0f) * V(s * 2.75f, 0f, 0.35f); p.y = Ground(p);
                    var post = new GameObject("Post").transform; post.SetParent(root, false); post.SetPositionAndRotation(p, Quaternion.Euler(0f, w.GiftYaw + (s < 0f ? 0f : 180f), 0f));
                    Piece("PostBase", Thrown("Gift_Base", 0f, 0f, 0f, 0.17f, 0f, 0.175f, 0.03f, 0.10f, 0.06f, 0.085f, 0.16f, 0.055f, 0.20f, 0.034f, 0.24f, 0.030f, 0.30f), iron, post, Vector3.zero, Quaternion.identity);
                    Piece("PostRod", TubeOf("Gift_Rod", k => 0.026f - 0.010f * k, 14, 12, V(0f, 0.2f, 0f), V(0f, 1.2f, 0f), V(0f, 2.05f, 0f), V(0.10f, 2.36f, 0f), V(0.30f, 2.44f, 0f), V(0.44f, 2.32f, 0f), V(0.40f, 2.20f, 0f), V(0.33f, 2.24f, 0f)), iron, post, Vector3.zero, Quaternion.identity);
                    Piece("PostCurl", TubeOf("Gift_Curl", k => 0.013f - 0.006f * k, 10, 10, V(0f, 1.72f, 0f), V(0.16f, 1.90f, 0f), V(0.26f, 2.12f, 0f), V(0.18f, 2.22f, 0f), V(0.12f, 2.12f, 0f), V(0.17f, 2.07f, 0f)), iron, post, Vector3.zero, Quaternion.identity);
                    foreach (float y in new[] { 0.62f, 1.25f, 1.88f }) Piece("PostKnot", Thrown("Gift_Knot", 0f, 0.022f, -0.030f, 0.040f, -0.014f, 0.046f, 0f, 0.040f, 0.014f, 0.022f, 0.030f), Brass(), post, V(0f, y, 0f), Quaternion.identity);
                    ForgedLantern(post, V(0.36f, 1.80f, 0f), 1.05f);
                    var l = new GameObject("Light").AddComponent<Light>(); l.transform.SetParent(post, false); l.transform.localPosition = V(0.36f, 1.93f, 0f); l.type = LightType.Point; l.color = new Color(1f, 0.68f, 0.34f); l.range = 5f; l.intensity = 1.6f; l.shadows = LightShadows.None;
                }
                return root.gameObject;
            }
            bool bread = w.P.Id == "baker";
            var table = ClothTable(w.Gift, w.GiftYaw, bread ? 1.75f : 1.5f, 0.78f, bread ? 0 : 2); table.SetParent(root, true);
            if (bread)
            {
                BreadTable(table);
                Lagan(table, V(0.66f, 0.008f, 0.16f), Quaternion.identity, 0.17f, Glaze(1)); for (int i = 0; i < 3; i++) Bread(table, V(0.66f, 0.045f + 0.035f * i, 0.16f), Quaternion.Euler(3f, 70f * i, 2f), i, 0.95f);
            }
            else
            {
                Lagan(table, V(0f, 0.004f, 0.02f), Quaternion.identity, 0.27f, Glaze(0));
                var plov = PlovHeap(table.TransformPoint(0f, 0.034f, 0.02f), 0.195f, 0.085f, 2.2f, 5200, 0.72f, 0.0001f, -0.05f); plov.SetParent(table, true); foreach (Transform c in plov) if (c.name.Contains("Iron") || c.name.Contains("Rim")) c.gameObject.SetActive(false);
                Teapot(table, V(-0.47f, 0f, 0.05f), 20f, 1.15f, GlazeBand(0), GlazeBand(1)); for (int i = 0; i < 4; i++) Piala(table, V(-0.62f + 0.115f * i + (i > 1 ? 0.72f : 0f), 0f, 0.27f - 0.05f * (i % 2)), 1f, GlazeBand(1));
                for (int i = 0; i < 3; i++) Bread(table, V(0.47f, 0.004f + 0.036f * i, -0.04f), Quaternion.Euler(3f * i, 80f * i, 2f), i, 0.95f);
            }
            var box = new GameObject("Body"); box.layer = Posht.Core.ProjectLayers.Environment; box.transform.SetParent(table, false); box.transform.localPosition = V(0f, -0.43f, 0f); box.AddComponent<BoxCollider>().size = V(bread ? 1.75f : 1.5f, 0.86f, 0.8f);
            return root.gameObject;
        }
    }
}
