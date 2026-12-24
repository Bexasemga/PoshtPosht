using System.Collections;
using System.Collections.Generic;
using Posht.Core;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.AI;

namespace Posht.App
{
    /// <summary>
    /// Продавцы открытых рядов. Прилавков около шестисот, раньше люди стояли у дюжины — ряды выглядели брошенными.
    /// Место есть у каждого второго прилавка (напротив — у соседнего, в шахматном порядке: проход остаётся шире 1,8 м),
    /// а самих людей — общий запас по профилю графики: стоят у ближайших к камере мест и переходят дальше вместе с ней.
    /// Облик постоянный: у места свой человек, и двух одинаковых рядом нет. Вечером, под брезентом, продавцов нет.
    /// Поручения выдают по <see cref="NpcDirector.poiSellers"/> — эти продавцы туда не входят.
    /// Модели — с покупателей и продавцов сцены, поэтому сцену пересобирать не нужно.
    /// </summary>
    public sealed class RowLife : MonoBehaviour
    {
        static readonly int[] Budget = { 8, 20, 56, 80 };                         // LOW, MEDIUM, HIGH, ULTRA
        const float Radius = 52f, Same = 11f, HallR = 40f;

        /// <summary>Прилавок со своим продавцом: каждый второй, напротив — соседний (шахматный порядок).</summary>
        static bool SellerStall(Transform st)
        {
            var p = st.position;
            int col = Mathf.RoundToInt((Mathf.Abs(st.right.x) > 0.5f ? p.x : p.z) / 2.2f);
            return ((col + (st.forward.x + st.forward.z > 0f ? 1 : 0)) & 1) == 0;
        }

        /// <summary>Кто торгует каким товаром; остальное — любой из общего списка.</summary>
        static readonly Dictionary<string, string[]> Who = new()
        {
            { "Textile", new[] { "Opa", "Kelin", "YoungWoman", "Granny2", "BuyerF" } }, { "Suzani", new[] { "Granny", "Opa", "Kelin" } },
            { "Adras", new[] { "Kelin", "YoungWoman", "Opa", "BuyerF" } }, { "Jewelry", new[] { "YoungWoman", "Businessman", "Opa" } },
            { "Flowers", new[] { "Granny2", "YoungWoman", "Kelin", "Opa" } }, { "Bread", new[] { "Opa", "Uncle", "Granny", "Vendor2", "Aka" } },
            { "Copper", new[] { "ElderWhite", "Uncle", "Elder", "Worker" } }, { "Knives", new[] { "Aka", "ElderWhite", "Worker", "Uncle" } },
            { "Plov", new[] { "Restaurateur", "Uncle", "Vendor2" } }, { "Samsa", new[] { "Restaurateur", "Vendor2", "Aka" } },
        };
        static readonly string[] Anyone = { "FruitSeller", "Uncle", "Granny", "Vendor2", "SpiceSeller", "Aka", "Opa", "ElderWhite", "Worker", "Granny2", "Elder", "Kelin" };

        sealed class Spot { public Vector3 pos; public Quaternion rot; public string who; public StallSeller live; public float d; public int cover = -1; }

        readonly List<Spot> _spots = new();
        readonly Dictionary<string, Transform> _models = new();
        readonly Dictionary<string, Stack<StallSeller>> _pool = new();
        [System.NonSerialized] public float limit = -1f;                          // съёмка: своё число продавцов
        Camera _cam;
        NpcDirector _npc;
        BlobShadows _blobs;
        StallCovers _covers;
        System.Func<float> _minutes;
        float _next, _nextTalk;
        bool _first = true, _ready;

        public int Spots => _spots.Count;
        public int Standing { get; private set; }

        public static RowLife Install(Camera cam, NpcDirector npc, System.Func<float> minutes, BlobShadows blobs)
        {
            if (!cam || !npc) return null;
            var r = new GameObject("[RowLife]").AddComponent<RowLife>();
            r._cam = cam; r._npc = npc; r._minutes = minutes; r._blobs = blobs;
            return r;
        }

        /// <summary>«SM_Stall_Fruit_W22» → «Fruit».</summary>
        public static string Kind(string stall)
        {
            var p = stall.Split('_');
            return p.Length > 2 ? p[2] : "";
        }

        IEnumerator Start()
        {
            yield return null; yield return null;                                  // сначала сетка путей и места зала (HallDressing)
            foreach (var p in _npc.prefabs) if (p && p.visual) _models[Name(p.name)] = p.visual;
            _covers = FindAnyObjectByType<StallCovers>(FindObjectsInactive.Include);
            var taken = new List<Vector3>();
            foreach (var s in FindObjectsByType<StallSeller>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                taken.Add(s.transform.position);
                var v = s.transform.Find("Visual");
                if (v && v.childCount > 0) _models.TryAdd(v.GetChild(0).name, v);
            }
            var pois = new List<Transform>(); var none = new List<StallSeller>();
            var points = new GameObject("RowPoints").transform;
            points.SetParent(transform, false);
            foreach (var st in HallLamps.Counters("SM_Stall_"))
            {
                var at = st.position;
                if (new Vector2(at.x, at.z).magnitude < HallR) continue;
                string kind = Kind(st.name);
                bool mine = SellerStall(st);
                if (mine && !Near(taken, st.TransformPoint(0f, 0f, 1f), 2.4f)) AddSpot(st, kind);
                // место покупателя: у края выкладки, подальше от продавца
                var look = st.TransformPoint(mine ? 0.35f : -0.3f, 0f, 1.3f);
                if (NavMesh.SamplePosition(look, out var hit, 0.5f, NavMesh.AllAreas) && !NearPoi(hit.position))
                {
                    var t = new GameObject("P").transform;
                    t.SetParent(points, false);
                    t.SetPositionAndRotation(hit.position, Quaternion.LookRotation(-st.forward));
                    pois.Add(t); none.Add(null);
                }
            }
            _npc.AddPoints(pois, none, System.Array.Empty<Transform>());
            Debug.Log($"[RowLife] мест продавцов {_spots.Count}, новых мест у прилавков {pois.Count}, обликов {_models.Count}");
            _ready = true;
        }

        static string Name(string prefab) => prefab.StartsWith("P_Npc_") ? prefab.Substring(6) : prefab;

        static bool Near(List<Vector3> all, Vector3 p, float r)
        {
            foreach (var a in all) if ((a - p).sqrMagnitude < r * r) return true;
            return false;
        }

        bool NearPoi(Vector3 p)
        {
            foreach (var a in _npc.pois) if (a && (a.position - p).sqrMagnitude < 0.9f * 0.9f) return true;
            return false;
        }

        void AddSpot(Transform st, string kind)
        {
            // справа от выкладки, вполоборота к проходу
            var p = st.TransformPoint(0.82f, 0f, 1.02f);
            if (!NavMesh.SamplePosition(p, out var hit, 0.45f, NavMesh.AllAreas)) return;
            p = hit.position;
            if (Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.4f, 0.16f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) return;
            var list = Who.TryGetValue(kind, out var w) ? w : Anyone;
            int seed = Mathf.Abs(Mathf.RoundToInt(p.x * 7.3f) * 31 + Mathf.RoundToInt(p.z * 5.1f));
            string who = null;
            foreach (var from in new[] { list, Anyone })
                for (int k = 0; k < from.Length && who == null; k++)
                {
                    var c = from[(seed + k) % from.Length];
                    if (!_models.ContainsKey(c)) continue;
                    bool twin = false;
                    foreach (var s in _spots) if (s.who == c && (s.pos - p).sqrMagnitude < Same * Same) { twin = true; break; }
                    if (!twin) who = c;
                }
            if (who == null) return;
            _spots.Add(new Spot { cover = _covers ? _covers.Find(st.position, 1.4f) : -1, pos = p, rot = st.rotation * Quaternion.Euler(0f, -24f - seed % 17, 0f), who = who });
        }

        void Update()
        {
            if (!_ready || !_cam) return;
            if (Time.unscaledTime >= _nextTalk) { _nextTalk = Time.unscaledTime + 0.4f; Talk(); }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.35f;
            Place();
        }

        void Place()
        {
            int tier = GraphicsProfileService.Current ? Mathf.Clamp((int)GraphicsProfileService.Current.tier, 0, 3) : 2;
            int max = limit >= 0f ? (int)limit : Budget[tier];
            float now = _minutes != null ? _minutes() : 12 * 60;
            if (_covers ? _covers.Share >= 1f : !BazaarClock.RowsOpen(now)) max = 0;
            bool laying = now < 8 * 60 + 30;                                       // утром раскладывают товар
            var eye = _cam.transform.position; var f = _cam.transform.forward;
            foreach (var s in _spots)
            {
                var to = s.pos - eye;
                s.d = to.magnitude;
                if (_covers && _covers.IsOn(s.cover)) { s.d = float.MaxValue; continue; }   // свой прилавок уже накрыт
                if (s.live) s.live.Laying = laying;
                if (s.d > Radius) { s.d = float.MaxValue; continue; }
                if (Vector3.Dot(to, f) < 0f) s.d = s.d * 1.7f + 4f;                 // за спиной — в последнюю очередь
                if (s.live) s.d -= 3f;                                             // уже стоящий не мигает на границе
            }
            _spots.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < _spots.Count; i++)
                if (_spots[i].live && (i >= max || _spots[i].d == float.MaxValue)) Release(_spots[i]);
            Standing = 0;
            int born = 0;
            for (int i = 0; i < _spots.Count && i < max; i++)
            {
                var s = _spots[i];
                if (s.d == float.MaxValue) break;
                if (!s.live && (_first || born < 6)) { Take(s); born++; }           // новый облик создаётся с нуля — не все в один кадр
                if (s.live) Standing++;
            }
            if (max > 0) _first = false;
        }

        void Take(Spot s)
        {
            if (!_pool.TryGetValue(s.who, out var stack)) _pool[s.who] = stack = new Stack<StallSeller>();
            var a = stack.Count > 0 ? stack.Pop() : Make(s.who);
            a.Stand(s.pos, s.rot);
            a.gameObject.SetActive(true);
            s.live = a;
        }

        void Release(Spot s)
        {
            s.live.gameObject.SetActive(false);
            _pool[s.who].Push(s.live);
            s.live = null;
        }

        StallSeller Make(string who)
        {
            var go = new GameObject("Row_" + who) { layer = ProjectLayers.NPC };
            go.transform.SetParent(transform, false);
            Instantiate(_models[who].gameObject, go.transform, false).name = "Visual";
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = 0.26f; c.height = 1.7f; c.center = new Vector3(0f, 0.85f, 0f);
            var o = go.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Capsule; o.radius = 0.26f; o.height = 1.7f; o.center = c.center;
            if (_blobs) _blobs.Add(go.transform, 0.32f);
            return go.AddComponent<StallSeller>();
        }

        /// <summary>Покупатель у прилавка рядом — продавец поворачивается к нему и разговаривает.</summary>
        void Talk()
        {
            foreach (var s in _spots)
            {
                if (!s.live) continue;
                Transform who = null; float best = 1.9f * 1.9f;
                foreach (var n in _npc.Active)
                {
                    if (n.Current != MarketNpc.State.Browse) continue;
                    float d = (n.transform.position - s.pos).sqrMagnitude;
                    if (d < best) { best = d; who = n.transform; }
                }
                s.live.Attend(who);
            }
        }
    }
}
