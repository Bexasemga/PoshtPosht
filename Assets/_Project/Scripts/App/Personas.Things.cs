using System.Collections.Generic;
using UnityEngine;
using Thing = Posht.App.PersonaTable.Thing;

namespace Posht.App
{
    /// <summary>Вещи из поручений и памятные подарки — крупным планом, формами из мастерской.</summary>
    public sealed partial class Personas
    {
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
                case Thing.Silk: SilkRoll(t, V(0f, 0.075f, 0f), 0f, 3); break;
                case Thing.Herbs: Herbs(t, Vector3.zero, 1f); break;
                case Thing.Dutar: Dutar(t, Vector3.zero, Quaternion.Euler(0f, 20f, 8f)); break;
                case Thing.Jar: Jar(t, Vector3.zero, 1f); break;
            }
        }

        /// <summary>Рулон ткани на деревянной палке, край чуть отвёрнут.</summary>
        void SilkRoll(Transform parent, Vector3 at, float yaw, int silk)
        {
            var r = new GameObject("SilkRoll").transform; r.SetParent(parent, false); r.localPosition = at; r.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Piece("Roll", TubeOf("Quest_Roll", k => k < 0.02f || k > 0.98f ? 0.055f : 0.072f, 28, 20, V(-0.30f, 0f, 0f), V(0f, 0f, 0f), V(0.30f, 0f, 0f)), SilkMat(silk), r, Vector3.zero, Quaternion.identity);
            Piece("RollRod", TubeOf("Quest_RollRod", k => 0.013f, 10, 2, V(-0.36f, 0f, 0f), V(0.36f, 0f, 0f)), Walnut(), r, Vector3.zero, Quaternion.identity);
        }

        /// <summary>Связка горных трав: стебли, листья и метёлки, перехваченные шёлковой лентой.</summary>
        void Herbs(Transform parent, Vector3 at, float scale)
        {
            var r = new GameObject("Herbs").transform; r.SetParent(parent, false); r.localPosition = at; r.localScale = Vector3.one * scale;
            Material stem = LitMat("herb_stem", null, new Color(0.30f, 0.40f, 0.16f), 0.25f), lilac = LitMat("herb_lilac", null, new Color(0.50f, 0.34f, 0.62f), 0.2f), yellow = LitMat("herb_yellow", null, new Color(0.86f, 0.66f, 0.16f), 0.2f);
            var stalk = TubeOf("Quest_Stalk", k => 0.0045f - 0.002f * k, 6, 8, V(0f, 0f, 0f), V(0.004f, 0.16f, 0f), V(0.035f, 0.40f, 0f));
            var head = Thrown("Quest_Head", 0f, 0f, 0f, 0.012f, 0.008f, 0.017f, 0.030f, 0.013f, 0.060f, 0.006f, 0.085f, 0f, 0.095f);
            var leaf = Thrown("Quest_Leaf", 0f, 0f, 0f, 0.011f, 0.018f, 0.013f, 0.034f, 0.006f, 0.058f, 0f, 0.068f);
            for (int i = 0; i < 22; i++)
            {
                float a = i * 137.5f, out01 = Mathf.Sqrt((i + 0.5f) / 22f), k = 0.86f + 0.14f * Mathf.Sin(i * 2.3f); var q = Quaternion.Euler(0f, a, 0f) * Quaternion.Euler(0f, 0f, -11f * out01);
                var s = new GameObject("Stalk").transform; s.SetParent(r, false); s.localPosition = Quaternion.Euler(0f, a, 0f) * V(0.030f * out01, 0f, 0f); s.localRotation = q; s.localScale = V(1f, k, 1f);
                Piece("Stem", stalk, stem, s, Vector3.zero, Quaternion.identity); Piece("Head", head, i % 3 == 0 ? yellow : lilac, s, V(0.034f, 0.39f, 0f), Quaternion.Euler(0f, 0f, -8f));
                for (int j = 0; j < 2; j++) Piece("Leaf", leaf, stem, s, V(0.012f + 0.006f * j, 0.22f + 0.07f * j, 0f), Quaternion.Euler(0f, 180f * j, -52f)).transform.localScale = V(1f, 1f, 0.3f);
            }
            Piece("Tie", Thrown("Quest_Tie", 0f, 0.036f, 0.118f, 0.044f, 0.124f, 0.045f, 0.146f, 0.037f, 0.152f), SilkMat(1), r, Vector3.zero, Quaternion.identity);
        }

        /// <summary>Дутар: грушевидный корпус, светлая дека, длинный гриф, две струны и колки.</summary>
        void Dutar(Transform parent, Vector3 at, Quaternion q)
        {
            var r = new GameObject("Dutar").transform; r.SetParent(parent, false); r.localPosition = at; r.localRotation = q; r.localScale = Vector3.one * 0.86f;
            var deck = LitMat("dutar_deck", null, new Color(0.80f, 0.60f, 0.36f), 0.55f); var bone = LitMat("dutar_bone", null, new Color(0.93f, 0.89f, 0.78f), 0.6f);
            var body = Thrown("Quest_DutarBody", 0f, 0f, 0f, 0.055f, 0.012f, 0.098f, 0.060f, 0.112f, 0.120f, 0.096f, 0.190f, 0.056f, 0.270f, 0.022f, 0.340f, 0f, 0.345f);
            Piece("DBody", body, Walnut(), r, Vector3.zero, Quaternion.identity).transform.localScale = V(1f, 1f, 0.72f);
            Piece("DDeck", body, deck, r, V(0f, 0.006f, 0.022f), Quaternion.identity).transform.localScale = V(0.93f, 0.965f, 0.60f);
            Piece("DNeck", TubeOf("Quest_DutarNeck", k => 0.0155f - 0.003f * k, 14, 4, V(0f, 0.30f, 0.012f), V(0f, 0.70f, 0.012f), V(0f, 1.06f, 0.006f)), Walnut(), r, Vector3.zero, Quaternion.identity);
            var fret = TubeOf("Quest_DutarFret", k => 0.0022f, 6, 2, V(-0.0165f, 0f, 0f), V(0.0165f, 0f, 0f)); for (int i = 0; i < 11; i++) Piece("DFret", fret, bone, r, V(0f, 0.36f + 0.60f * (1f - Mathf.Pow(0.9f, i)), 0.026f), Quaternion.identity);
            var str = TubeOf("Quest_DutarString", k => 0.0011f, 5, 2, V(0f, 0.055f, 0.098f), V(0f, 0.30f, 0.052f), V(0f, 1.00f, 0.024f));
            for (int s = -1; s <= 1; s += 2)
            {
                Piece("DString", str, Brass(), r, V(0.006f * s, 0f, 0f), Quaternion.identity);
                Piece("DPeg", TubeOf("Quest_DutarPeg", k => 0.005f + 0.005f * k, 8, 3, V(0f, 0f, 0f), V(0.055f, 0f, 0f)), bone, r, V(0f, 1.00f + 0.035f * s, 0.008f), Quaternion.Euler(0f, s > 0 ? 0f : 180f, 0f));
            }
            Piece("DBridge", TubeOf("Quest_DutarBridge", k => 0.004f, 6, 2, V(-0.022f, 0f, 0f), V(0.022f, 0f, 0f)), bone, r, V(0f, 0.075f, 0.092f), Quaternion.identity);
        }

        /// <summary>Глазурованный горшочек мёда под полотняной крышкой.</summary>
        void Jar(Transform parent, Vector3 at, float scale)
        {
            var r = new GameObject("HoneyJar").transform; r.SetParent(parent, false); r.localPosition = at; r.localScale = Vector3.one * scale;
            Piece("JarBody", Thrown("Quest_Jar", 0f, 0f, 0f, 0.070f, 0f, 0.078f, 0.010f, 0.108f, 0.070f, 0.112f, 0.120f, 0.092f, 0.175f, 0.070f, 0.200f, 0.074f, 0.215f, 0f, 0.215f), GlazeBand(1), r, Vector3.zero, Quaternion.identity);
            Piece("JarCloth", Thrown("Quest_JarCloth", 0f, 0.098f, 0.180f, 0.090f, 0.196f, 0.080f, 0.212f, 0.076f, 0.226f, 0.040f, 0.234f, 0f, 0.236f), SilkMat(1), r, Vector3.zero, Quaternion.identity);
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
            bool on = w.Done < w.P.Steps.Length && !Locked(w) && (_busy == null || _busy == w && _cooked) && !Talking && !(_cook && _cook.Playing) && w.Actor.gameObject.activeInHierarchy && (_cam.transform.position - w.Actor.position).sqrMagnitude < 45f * 45f;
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
            if (w.P.Id is "tailor" or "singer" or "doctor")
            {   // небольшой стол у края прохода: шёлк, дутар с фонарём или травы с мёдом
                bool silk = w.P.Id == "tailor", song = w.P.Id == "singer";
                var small = ClothTable(w.Gift, w.GiftYaw, 1.15f, 0.55f, silk ? -1 : song ? 3 : 2); small.SetParent(root, true);
                if (silk) for (int i = 0; i < 6; i++) SilkRoll(small, V(-0.12f + 0.24f * (i % 2), 0.075f + 0.125f * (i / 3), -0.15f + 0.15f * (i % 3) + (i > 2 ? 0.03f : 0f)), i % 2 * 4f - 2f, i % 4);
                else if (song) { Dutar(small, V(-0.42f, 0.10f, 0f), Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, -90f)); ForgedLantern(small, V(0.40f, 0f, -0.14f), 0.8f); Teapot(small, V(0.30f, 0f, 0.16f), 30f, 0.95f, GlazeBand(0), GlazeBand(1)); Piala(small, V(0.08f, 0f, 0.19f), 1f, GlazeBand(1)); }
                else { for (int i = 0; i < 3; i++) Herbs(small, V(-0.38f + 0.20f * i, 0f, -0.10f + 0.05f * (i % 2)), 0.72f); for (int i = 0; i < 3; i++) Jar(small, V(0.20f + 0.15f * i, 0f, 0.02f - 0.12f * (i % 2)), 0.62f + 0.08f * (i % 2)); }
                var solid = new GameObject("Body") { layer = Posht.Core.ProjectLayers.Environment }; solid.transform.SetParent(small, false); solid.transform.localPosition = V(0f, -0.43f, 0f); solid.AddComponent<BoxCollider>().size = V(1.15f, 0.86f, 0.57f);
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
