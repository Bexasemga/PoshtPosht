using System.Collections.Generic;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Люди одеты по сезону: зимой чапаны, куртки, шапки и пуховые платки, летом соломенные шляпы, у части женщин зонт — от солнца или от дождя.
    /// Вещь — отдельный меш на костях самого человека (<see cref="SeasonWearSet"/>), поэтому идёт за любой позой. Надевает понемногу: по несколько
    /// человек за проверку, ближние первыми. Кто под куполом, шляпу и зонт не носит.
    /// </summary>
    [DefaultExecutionOrder(9000)]
    public sealed class SeasonWear : MonoBehaviour
    {
        const float Range = 90f;
        const int PerScan = 10;
        static readonly HashSet<string> Ladies = new() { "YoungWoman", "Kelin", "BuyerF", "Granny", "Granny2", "Opa" };

        sealed class Person
        {
            public Animator An; public SeasonWearSet.Item Item; public Renderer Body; public LODGroup Lod; public LOD[] Plain;
            public Renderer[] Winter, Summer; public GameObject Umbrella; public bool Lady, RainUmbrella;
            public Transform Arm, Fore, Hand; public int On;
        }

        Camera _cam; Atmosphere _atm; SeasonWearSet _set;
        readonly Dictionary<string, SeasonWearSet.Item> _items = new();
        readonly Dictionary<Animator, Person> _all = new();
        readonly List<Person> _umbrellas = new();
        readonly List<Animator> _gone = new();
        float _next;

        public int Dressed { get; private set; }
        public int Umbrellas => _umbrellas.Count;

        public static SeasonWear Install(Camera cam, Atmosphere atm)
        {
            var set = Resources.Load<SeasonWearSet>("Wear/SeasonWearSet");
            if (!set || !cam || !atm || AutoRun.Filming) return null;
            var w = new GameObject("[SeasonWear]").AddComponent<SeasonWear>();
            w._cam = cam; w._atm = atm; w._set = set;
            foreach (var i in set.items) w._items[i.who] = i;
            return w;
        }

        /// <summary>0 — своё, 1 — зимнее, 2 — летнее.</summary>
        static int Wanted => Seasons.State.Snow > 0.12f || Seasons.Weights.w > 0.5f ? 1 : Seasons.Weights.y > 0.5f ? 2 : 0;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.4f;
            var c = _cam.transform.position; int want = Wanted, left = PerScan;
            foreach (var p in _all) if (!p.Key) _gone.Add(p.Key);
            foreach (var g in _gone) { _umbrellas.Remove(_all[g]); _all.Remove(g); }
            _gone.Clear();
            Dressed = 0;
            foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!a.isHuman) continue;
                float d2 = (a.transform.position - c).sqrMagnitude; if (d2 > Range * Range) continue;
                if (!_all.TryGetValue(a, out var p)) { if (left <= 0) continue; p = Meet(a); _all[a] = p; }
                if (p.Item.who == null) continue;
                if (p.On != want && left > 0) { Dress(p, want); left--; }
                if (p.On == 1) Dressed++;
                Umbrella(p, d2);
            }
            if (left <= 0) _next = Time.unscaledTime + 0.05f;                             // одеваем дальше без паузы
        }

        Person Meet(Animator a)
        {
            var p = new Person { An = a };
            foreach (var r in a.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = r.sharedMesh; if (!m) continue;
                int i = m.name.IndexOf("_Body"); if (i < 4 || !m.name.StartsWith("SM_") || (m.name.Contains("_LOD") && !m.name.EndsWith("_LOD0"))) continue;
                string who = m.name.Substring(3, i - 3);
                if (!_items.TryGetValue(who, out p.Item)) return p;
                p.Body = r; p.Lod = a.GetComponentInChildren<LODGroup>(true); p.Lady = Ladies.Contains(who);
                p.Arm = a.GetBoneTransform(HumanBodyBones.LeftUpperArm); p.Fore = a.GetBoneTransform(HumanBodyBones.LeftLowerArm); p.Hand = a.GetBoneTransform(HumanBodyBones.LeftHand);
                break;
            }
            return p;
        }

        void Dress(Person p, int want)
        {
            p.On = want;
            if (want == 1) p.Winter ??= Sew(p, "Winter", (p.Item.winter, p.Item.winterBones, p.Item.winterMats), (p.Item.winterFar, p.Item.winterFarBones, p.Item.winterFarMats));
            if (want == 2 && p.Item.summer) p.Summer ??= Sew(p, "Summer", (p.Item.summer, p.Item.summerBones, p.Item.summerMats), default);
            var on = want == 1 ? p.Winter : want == 2 ? p.Summer : null;
            foreach (var set in new[] { p.Winter, p.Summer }) if (set != null) foreach (var r in set) r.gameObject.SetActive(set == on);
            if (!p.Lod) return;
            p.Plain ??= p.Lod.GetLODs();
            var l = (LOD[])p.Plain.Clone();
            if (on != null)
                for (int i = 0; i < l.Length; i++)
                {
                    var rs = new List<Renderer>(l[i].renderers) { on[Mathf.Min(i, on.Length - 1)] };
                    l[i].renderers = rs.ToArray();
                }
            p.Lod.SetLODs(l);
        }

        static Renderer[] Sew(Person p, string name, params (Mesh mesh, string[] bones, Material[] mats)[] parts)
        {
            var map = new Dictionary<string, Transform>();
            foreach (var t in p.An.GetComponentsInChildren<Transform>(true)) map.TryAdd(t.name, t);
            var res = new List<Renderer>();
            foreach (var (mesh, bones, mats) in parts)
            {
                if (!mesh) continue;
                var go = new GameObject("Wear_" + name + res.Count) { layer = p.Body.gameObject.layer };
                go.transform.SetParent(p.Body.transform.parent, false);
                go.transform.SetLocalPositionAndRotation(p.Body.transform.localPosition, p.Body.transform.localRotation); go.transform.localScale = p.Body.transform.localScale;
                var r = go.AddComponent<SkinnedMeshRenderer>();
                var bs = new Transform[bones.Length];
                for (int i = 0; i < bs.Length; i++) bs[i] = map.TryGetValue(bones[i], out var b) ? b : p.An.transform;
                r.sharedMesh = mesh; r.bones = bs; r.sharedMaterials = mats;
                var body = (SkinnedMeshRenderer)p.Body;
                r.rootBone = body.rootBone; r.localBounds = body.localBounds; r.quality = SkinQuality.Bone4;
                r.shadowCastingMode = body.shadowCastingMode; r.receiveShadows = true; r.lightProbeUsage = body.lightProbeUsage; r.renderingLayerMask = body.renderingLayerMask;
                res.Add(r);
            }
            return res.ToArray();
        }

        // ------------------------------------------------------------------ зонт
        void Umbrella(Person p, float d2)
        {
            if (!p.Lady || !p.Hand) return;
            // решает тот же человек всегда одинаково: примерно каждая вторая
            bool chosen = ((p.An.gameObject.GetHashCode() * 7919) >> 3 & 1) == 0;
            var at = p.An.transform.position;
            bool outside = at.y > -0.6f && at.x * at.x + at.z * at.z > 36f * 36f && (_atm.Roofs == null || !_atm.Roofs.Ready || _atm.Roofs.Height(at.x, at.z) < at.y + 2.4f);
            bool rain = _atm.Weather.Rain > 0.15f, sun = Seasons.Weights.y > 0.5f && !rain && _atm.Weather.Rain < 0.02f;
            bool walk = !Has(p.An, "Sitting") && !Has(p.An, "Dancing");
            bool on = chosen && outside && walk && (rain || sun) && d2 < 60f * 60f;
            if (on && (!p.Umbrella || p.RainUmbrella != rain))
            {
                if (p.Umbrella) Destroy(p.Umbrella);
                var src = rain ? _set.umbrellaRain : _set.umbrellaSun; if (!src) return;
                p.Umbrella = Instantiate(src, p.An.transform); p.RainUmbrella = rain;
                foreach (var t in p.Umbrella.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = p.Body.gameObject.layer;
            }
            if (p.Umbrella && p.Umbrella.activeSelf != on) p.Umbrella.SetActive(on);
            bool listed = _umbrellas.Contains(p);
            if (on && !listed) _umbrellas.Add(p); else if (!on && listed) _umbrellas.Remove(p);
        }

        static bool Has(Animator a, string name)
        {
            foreach (var x in a.parameters) if (x.name == name && x.type == AnimatorControllerParameterType.Bool) return a.GetBool(name);
            return false;
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;                                             // на паузе поза не пересчитана: не накапливаем
            foreach (var p in _umbrellas)
            {
                if (!p.An || !p.An.isActiveAndEnabled) continue;
                var t = p.An.transform;
                Vector3 f = t.forward, r = t.right, u = Vector3.up;
                p.Arm.rotation = Quaternion.FromToRotation(p.Fore.position - p.Arm.position, -u * 0.86f + f * 0.32f - r * 0.2f) * p.Arm.rotation;
                p.Fore.rotation = Quaternion.FromToRotation(p.Hand.position - p.Fore.position, u * 0.62f + f * 0.72f + r * 0.12f) * p.Fore.rotation;
                var hand = p.Hand.position + (p.Hand.position - p.Fore.position).normalized * 0.07f;
                p.Umbrella.transform.SetPositionAndRotation(hand, Quaternion.LookRotation(f, u + r * 0.10f - f * 0.05f));
            }
        }
    }
}
