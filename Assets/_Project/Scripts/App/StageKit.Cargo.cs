using System.Collections.Generic;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Мешок и корзина с лепёшками: общие для поручений (Personas) и груза на тачке (CargoSkins).</summary>
    public abstract partial class StageKit
    {
        private protected Material Burlap() => LitMat("burlap", Tex(512, (x, y) =>
        {
            float a = 0.5f + 0.5f * Mathf.Sin(x * 300f), b = 0.5f + 0.5f * Mathf.Sin(y * 300f), n = Fbm(x * 6f + 40f, y * 6f + 40f), f = Fbm(x * 50f + 90f, y * 8f + 90f);
            var c = Color.Lerp(new Color(0.40f, 0.28f, 0.15f), new Color(0.80f, 0.65f, 0.42f), 0.25f + 0.45f * Mathf.Max(a, b) + 0.5f * (n - 0.5f) + 0.3f * (f - 0.5f)); c.a = 1f; return c;
        }), Color.white, 0.10f);

        private protected void Sack(Transform t, bool coal)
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

        private protected void Basket(Transform t)
        {
            var weave = LitMat("basket", Tex(512, (x, y) => { float u = (x * 0.5f + 0.5f) * 44f, v = (y * 0.5f + 0.5f) * 14f; bool o = ((Mathf.FloorToInt(u) + Mathf.FloorToInt(v)) & 1) == 0; float r = Mathf.Sin(Mathf.Repeat(o ? v : u, 1f) * Mathf.PI); var c = Color.Lerp(new Color(0.24f, 0.13f, 0.05f), new Color(0.78f, 0.55f, 0.27f), r * (o ? 1f : 0.8f)) * (0.85f + 0.3f * Fbm(x * 9f + 30f, y * 9f + 30f)); c.a = 1f; return c; }), Color.white, 0.2f);
            Piece("BasketBody", Thrown("Quest_Basket", 0f, 0f, 0f, 0.15f, 0f, 0.165f, 0.01f, 0.195f, 0.07f, 0.215f, 0.13f, 0.222f, 0.142f, 0.212f, 0.146f, 0.200f, 0.13f, 0.180f, 0.07f, 0.15f, 0.02f, 0f, 0.015f), weave, t, Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 6; i++) { float a = i * 1.05f; Bread(t, V(Mathf.Sin(a) * 0.075f, 0.075f + 0.022f * i, Mathf.Cos(a) * 0.065f), Quaternion.Euler(16f * Mathf.Cos(a), 60f * i, 16f * Mathf.Sin(a)), i, 0.92f); }
            var cloth = Mound("Quest_Napkin", 0.19f, (k, a) => 0.012f + 0.012f * Mathf.Sin(a * 8f) * k * k - 0.05f * k * k * k, 96, 18);
            Piece("Napkin", cloth, SilkMat(1), t, V(-0.10f, 0.150f, -0.09f), Quaternion.Euler(20f, 0f, 24f)).transform.localScale = V(0.62f, 1f, 0.62f);
        }
    }
}
