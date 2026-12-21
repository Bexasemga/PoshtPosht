using System.Collections.Generic;
using System.Linq;
using Posht.EditorTools.Art;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Задний план: город за краем карты, чтобы между домами периметра не было видно пустоты.
    /// — земля до горизонта (плоскость 1400 м чуть ниже площадки, без коллайдера);
    /// — ворота-тупики в проулках между домами периметра;
    /// — сплошное кольцо панелек (5–9 этажей) сразу за границей карты, углы перекрыты;
    /// — второй ряд башен и девятиэтажек для силуэта.
    /// Модели — BlenderScripts/generate_backdrop.py. Всё за границей Bound: без коллайдеров и теней, NavMesh не трогает.
    /// Свой генератор случайных чисел — не сдвигает раскладку остальной сцены.
    /// </summary>
    public static class ChorsuBackdropDresser
    {
        const string Folder = ChorsuArtDresser.EnvFolder + "/Backdrop";
        const float Half = ChorsuGreyboxBuilder.AreaSize / 2f;

        const string East = "Assets/_Project/Art/Models/Environment/East";
        static readonly int[] EastWidths = { 11, 14, 17, 20, 23 };
        static readonly (int w, int fl)[] Tall = { (14, 4), (14, 5), (20, 4), (20, 5), (17, 4) };

        public static void Dress(GameObject greyboxRoot, Transform art, ChorsuArtDresser.Report rep)
        {
            var root = new GameObject("Art_Backdrop").transform;
            root.SetParent(art, false);
            var rng = new System.Random(91);

            // --- земля до горизонта
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Backdrop_Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(root, false);
            ground.transform.position = new Vector3(0, -0.03f, 0);
            ground.transform.localScale = new Vector3(140f, 1f, 140f);
            var gr = ground.GetComponent<MeshRenderer>();
            gr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PaletteMaterials.PathFor("PaveDark"));
            gr.shadowCastingMode = ShadowCastingMode.Off;

            // --- ворота в проулках периметра (в дальнем конце, лицом во двор)
            var perimeter = greyboxRoot.transform.Find("Perimeter");
            if (perimeter != null)
            {
                var gates = new GameObject("Alley_Gates").transform;
                gates.SetParent(root, false);
                int n = 0;
                for (int side = 0; side < 4; side++)
                {
                    var houses = perimeter.Cast<Transform>()
                        .Where(b => b.name.StartsWith($"Building_{side}_"))
                        .Select(b => (t: Along(side, b.position), w: Width(side, b.localScale)))
                        .OrderBy(x => x.t).ToList();
                    for (int i = 0; i + 1 < houses.Count; i++)
                    {
                        float a = houses[i].t + houses[i].w / 2, b = houses[i + 1].t - houses[i + 1].w / 2;
                        if (b - a < 1f || b - a > 6f) continue;
                        var (pos, yaw) = OnSide(side, (a + b) / 2, Half - 1.4f);
                        if (ChorsuArtDresser.Place($"{Folder}/SM_Alley_Gate.fbx", gates, pos, yaw, rep)) n++;
                    }
                }
                rep.Backdrop += n;
            }

            // --- первый ряд: низкие восточные дома за границей (1–3 этажа), фасады внутрь
            var row1 = new GameObject("Backdrop_Row1").transform;
            row1.SetParent(root, false);
            for (int side = 0; side < 4; side++)
            {
                float t = -Half - 16f, end = Half + 16f;
                while (t < end)
                {
                    int w = EastWidths[rng.Next(EastWidths.Length)];
                    int fl = 1 + rng.Next(3);
                    var (pos, yaw) = OnSide(side, t + w / 2f, Half + 8.5f + (float)rng.NextDouble() * 1.5f);
                    if (ChorsuArtDresser.Place($"{East}/SM_East_{w}_{fl}_{rng.Next(4)}.fbx", row1, pos, yaw, rep) != null) rep.Backdrop++;
                    t += w + 2f + (float)rng.NextDouble() * 2f;
                }
            }

            // --- второй ряд: дома повыше (3–5 этажей) вразбивку — силуэт над крышами первого ряда
            var row2 = new GameObject("Backdrop_Row2").transform;
            row2.SetParent(root, false);
            for (int side = 0; side < 4; side++)
            {
                float t = -Half - 30f + (float)rng.NextDouble() * 10f;
                while (t < Half + 30f)
                {
                    var (w, fl) = Tall[rng.Next(Tall.Length)];
                    // юг — за куполом со стороны спауна: купол должен стоять на фоне неба, там только невысокие
                    if (side == 1) { w = 17; fl = 3; }
                    var (pos, yaw) = OnSide(side, t + w / 2f, Half + 30f + (float)rng.NextDouble() * 12f);
                    if (ChorsuArtDresser.Place($"{East}/SM_East_{w}_{fl}_{rng.Next(4)}.fbx", row2, pos, yaw + (float)(rng.NextDouble() * 6 - 3), rep) != null) rep.Backdrop++;
                    t += w + 8f + (float)rng.NextDouble() * 10f;
                }
            }

            // дальний план без теней: дешевле, и тень от 9-этажки не ложится на базар
            foreach (var row in new[] { row1, row2 })
                foreach (var r in row.GetComponentsInChildren<Renderer>(true))
                    r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // сторона периметра (как в ChorsuGreyboxBuilder.BuildPerimeter): 0 — север (+Z), 1 — юг, 2 — восток (+X), 3 — запад
        static float Along(int side, Vector3 v) => side < 2 ? v.x : v.z;
        static float Width(int side, Vector3 s) => side < 2 ? s.x : s.z;

        /// <summary>Точка на стороне: t — вдоль стороны, dist — от центра карты наружу; yaw — фасад (+Z модели) внутрь.</summary>
        static (Vector3 pos, float yaw) OnSide(int side, float t, float dist) => side switch
        {
            0 => (new Vector3(t, 0, dist), 180f),
            1 => (new Vector3(t, 0, -dist), 0f),
            2 => (new Vector3(dist, 0, t), -90f),
            _ => (new Vector3(-dist, 0, t), 90f),
        };
    }
}
