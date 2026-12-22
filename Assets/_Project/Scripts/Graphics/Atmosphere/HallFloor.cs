using System.Collections.Generic;
using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>
    /// Пол зала — три поправки при запуске.
    /// Тени у прилавков: пятна [ContactAO] собраны по рамкам вдоль осей мира, а прилавки стоят по кругу — углы рамок торчали в проход
    /// чёрной «сажей». Находим эти пятна и поворачиваем по самому предмету. Если генератор когда-нибудь сделает это сам, здесь ничего не совпадёт
    /// и меш останется как есть.
    /// Лужи: тонкий слой воды на плитке, сквозь него видно пол (_Clear), а не тёмные диски, похожие на грязь.
    /// Чаша у центральной колонны: зеркало воды в сцене вдвое уже чаши и целиком спрятано в постаменте — растягиваем до бортика.
    /// Заодно на площади: у столбиков-указателей пятно по размаху стрелок лежало чёрным квадратом — оставляем тень столбика.
    /// </summary>
    public static class HallFloor
    {
        const float HallR = 35.4f;

        public static void Tune()
        {
            int turned = TurnShadows();
            int puddles = ClearPuddles();
            bool basin = FillBasin();
            var soft = GameObject.Find("Hall_ContactShadows");
            int stains = GroundStains.Soften(soft && soft.TryGetComponent<MeshRenderer>(out var sr) ? sr.sharedMaterial : null);
            Debug.Log($"[HallFloor] теней повёрнуто по предметам {turned}, прозрачных луж {puddles}, пятен смягчено {stains}, вода в чаше {(basin ? "расширена" : "без правки")}");
        }

        static int TurnShadows()
        {
            var ao = GameObject.Find("[ContactAO]");
            var mf = ao ? ao.GetComponent<MeshFilter>() : null;
            if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return 0;
            var mesh = Object.Instantiate(mf.sharedMesh);                       // копия: ассет не портим
            mesh.name = "ContactAO_Hall";
            var v = mesh.vertices;
            var c = mesh.colors;
            if (v.Length < 4 || c.Length != v.Length) return 0;

            // пятно — четыре вершины подряд; раскладываем по клеткам 1 м, чтобы не перебирать все на каждый предмет
            var grid = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i + 3 < v.Length; i += 4)
            {
                var m = (v[i] + v[i + 2]) * 0.5f;
                var key = (Mathf.FloorToInt(m.x), Mathf.FloorToInt(m.z));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }

            int n = 0;
            var done = new HashSet<int>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var b = mr.bounds;
                bool pole = mr.name.Contains("Signpost");
                if (!pole && b.center.x * b.center.x + b.center.z * b.center.z > HallR * HallR || b.size.y < 0.15f || b.size.x > 9f || b.size.z > 9f) continue;
                float yaw = Mathf.Repeat(mr.transform.eulerAngles.y, 90f);
                if (!pole && (yaw < 3f || yaw > 87f || Mathf.Abs(mr.transform.up.y) < 0.98f)) continue;   // стоит вдоль осей или лежит — рамка верна
                float pad = Mathf.Clamp(0.25f + 0.1f * b.size.y, 0.3f, 0.6f);                  // как в ChorsuContactAO
                int gx = Mathf.FloorToInt(b.center.x), gz = Mathf.FloorToInt(b.center.z);
                for (int x = gx - 1; x <= gx + 1; x++)
                    for (int z = gz - 1; z <= gz + 1; z++)
                    {
                        if (!grid.TryGetValue((x, z), out var list)) continue;
                        foreach (int i in list)
                        {
                            if (done.Contains(i)) continue;
                            var m = (v[i] + v[i + 2]) * 0.5f;
                            var half = (v[i + 2] - v[i]) * 0.5f;
                            if (Mathf.Abs(m.x - b.center.x) > 0.16f || Mathf.Abs(m.z - b.center.z) > 0.16f || m.y > b.min.y + 0.35f || m.y < b.min.y - 0.35f) continue;
                            if (Mathf.Abs(half.x - b.extents.x - pad) > 0.32f || Mathf.Abs(half.z - b.extents.z - pad) > 0.32f) continue;
                            if (pole) Shrink(mr.transform.position, v, c, i, m.y); else Turn(mr, v, c, i, m.y);
                            done.Add(i);
                            n++;
                        }
                    }
            }
            mesh.vertices = v;
            mesh.colors = c;
            mf.sharedMesh = mesh;
            return n;
        }

        /// <summary>Пятно по местной рамке предмета: чуть уже самого предмета (наверху козырёк шире основания), мягкий край 0.4 м.</summary>
        static void Turn(MeshRenderer mr, Vector3[] v, Color[] c, int i, float y)
        {
            var lb = mr.localBounds;
            var t = mr.transform;
            const float soft = 0.4f;
            var at = t.TransformPoint(new Vector3(lb.center.x, lb.min.y, lb.center.z));
            var right = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized;
            var fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            var scale = t.lossyScale;
            float hx = lb.extents.x * Mathf.Abs(scale.x) * 0.96f, hz = lb.extents.z * Mathf.Abs(scale.z) * 0.8f;
            at.y = y;
            var x = right * (hx + soft); var z = fwd * (hz + soft);
            v[i] = at - x - z; v[i + 1] = at - x + z; v[i + 2] = at + x + z; v[i + 3] = at + x - z;
            for (int k = 0; k < 4; k++) c[i + k] = new Color(hx / (hx + soft), hz / (hz + soft), 0f, Mathf.Min(c[i + k].a, 0.62f));
        }

        /// <summary>Тень столбика: пятно у основания, а не на весь размах стрелок.</summary>
        static void Shrink(Vector3 at, Vector3[] v, Color[] c, int i, float y)
        {
            const float half = 0.12f, soft = 0.3f, k = half + soft;
            v[i] = new Vector3(at.x - k, y, at.z - k); v[i + 1] = new Vector3(at.x - k, y, at.z + k);
            v[i + 2] = new Vector3(at.x + k, y, at.z + k); v[i + 3] = new Vector3(at.x + k, y, at.z - k);
            for (int j = 0; j < 4; j++) c[i + j] = new Color(half / k, half / k, 0f, 0.5f);
        }

        /// <summary>Чаша r 1.95 с водой до r 1.76: диск единичного поперечника, в сцене ему задан радиус вместо поперечника.</summary>
        static bool FillBasin()
        {
            var water = GameObject.Find("Water");
            if (!water) return false;
            foreach (Transform t in water.transform)
            {
                var p = t.position;
                if (p.x * p.x + p.z * p.z > 0.01f || p.y > 2f || t.localScale.x > 3f) continue;
                t.localScale = new Vector3(3.52f, 1f, 3.52f);
                return true;
            }
            return false;
        }

        static int ClearPuddles()
        {
            var root = GameObject.Find("Hall_Puddles");
            if (!root) return 0;
            Material mat = null;
            int n = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.sharedMaterial) continue;
                if (!mat)
                {
                    mat = new Material(r.sharedMaterial) { name = "M_HallPuddle" };
                    mat.SetFloat("_Clear", 1f);
                    mat.SetColor("_Water", new Color(0.05f, 0.06f, 0.065f, 1f));
                    mat.SetColor("_Wet", new Color(0.09f, 0.08f, 0.07f, 0.34f));
                }
                r.sharedMaterial = mat;
                n++;
            }
            return n;
        }
    }
}
