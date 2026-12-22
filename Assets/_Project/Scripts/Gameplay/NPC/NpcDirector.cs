using System.Collections.Generic;
using Posht.Core.Events;
using UnityEngine;

namespace Posht.Gameplay.NPC
{
    /// <summary>
    /// Толпа базара вокруг игрока (бриф, раздел 8): пул из poolSize покупателей, активны не больше maxActive
    /// в радиусе activeRadius — дальних (despawnRadius) возвращаем в пул и выпускаем снова у прилавков поближе.
    /// Логика ближних NPC — каждый кадр, дальних (> nearLogicRadius) — farLogicHz раз в секунду;
    /// аниматоры за кадром не считаются (Animator.cullingMode = CullCompletely, задаёт генератор).
    /// Точки интереса — места покупателя перед прилавками (смотрят на прилавок); у части есть продавец.
    /// </summary>
    public sealed class NpcDirector : MonoBehaviour, INpcWorld
    {
        public MarketNpc[] prefabs;
        public Transform[] pois;
        [Tooltip("Продавец для точки интереса с тем же индексом (может быть пусто)")]
        public StallSeller[] poiSellers;
        [Tooltip("Точки прогулки по улице/площади: NPC проходят через них, не останавливаясь у прилавка")]
        public Transform[] walkPoints;
        public int poolSize = 20;
        public int maxActive = 16;
        /// <summary>Потолок толпы по графическому профилю; время суток (BazaarLife) умножает именно его.</summary>
        public int BudgetMax { get; private set; } = 16;
        public float activeRadius = 45f;
        public float despawnRadius = 65f;
        public float nearLogicRadius = 25f;
        public float farLogicHz = 4f;
        [Tooltip("Дальше — аниматор NPC выключен (профили графики, этап 10)")]
        public float animatorDistance = 999f;
        public float poiSearchRadius = 30f;
        public int seed = 7;

        readonly List<MarketNpc> _active = new();
        readonly Stack<MarketNpc> _pool = new();
        readonly Dictionary<MarketNpc, float> _nextTick = new();
        readonly Dictionary<Transform, int> _poiIndex = new();
        readonly List<int> _sellerPois = new();
        int[] _occupancy;
        Transform _player;
        System.Random _rng;
        float _nextRefill, _nextPairing;

        /// <summary>Во сколько раз толпа больше обычной: под куполом тесно, на улице просторно (HallDressing).</summary>
        public float Boost { get; set; } = 1f;
        /// <summary>Часть базара, отгороженная стеной (зал под куполом): новые прохожие выходят там же, где игрок, а не за стеной.</summary>
        public System.Func<Vector3, bool> Zone { get; set; }
        /// <summary>Точку сейчас не видно: сначала пробуем выпустить прохожего там, чтобы он не возник на глазах.</summary>
        public System.Func<Vector3, bool> Hidden { get; set; }

        const float HiddenWithin = 38f;

        int Cap => Mathf.Min(Mathf.RoundToInt(maxActive * Boost), _active.Count + _pool.Count);

        public IReadOnlyList<MarketNpc> Active => _active;
        public int PooledCount => _pool.Count;
        public int TotalBrowses { get; private set; }
        public int TotalChats { get; private set; }

        /// <summary>
        /// Бюджет толпы из графического профиля (этап 10). До Init задаёт и размер пула; после Init — только лимиты
        /// (лишние активные NPC сразу уходят в пул, дальние первыми).
        /// </summary>
        public void ApplyBudget(int pool, int max, float radius, float nearRadius, float farHz, float animDistance)
        {
            if (_rng == null) poolSize = pool;
            maxActive = Mathf.Min(max, _rng == null ? pool : _active.Count + _pool.Count);
            BudgetMax = maxActive;
            activeRadius = radius;
            despawnRadius = radius + 20f; // запас, чтобы NPC на границе не мигали
            nearLogicRadius = nearRadius;
            farLogicHz = Mathf.Max(0.5f, farHz);
            animatorDistance = animDistance;
            if (_player == null) return;
            var pp = _player.position;
            while (_active.Count > maxActive)
            {
                int far = 0;
                for (int i = 1; i < _active.Count; i++)
                    if (Flat(_active[i].transform.position - pp) > Flat(_active[far].transform.position - pp)) far = i;
                Despawn(far);
            }
        }

        public void Init(EventBus events, Transform player)
        {
            _player = player;
            _rng = new System.Random(seed);
            _occupancy = new int[pois.Length];
            for (int i = 0; i < pois.Length; i++)
            {
                _poiIndex[pois[i]] = i;
                if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) _sellerPois.Add(i);
            }

            _events = events;
            CreateNpcs(0, poolSize);
            // стартовое заполнение — в первом Update: Init зовётся из Awake установщика, а NavMeshSurface
            // регистрирует сетку в своём OnEnable позже — агенты, включённые раньше, не вставали на NavMesh и стояли
            _initialFill = true;
        }

        bool _initialFill;
        EventBus _events;

        // пул создаётся под выключенным контейнером: иначе NavMeshAgent каждого NPC сразу пытается встать
        // на NavMesh в точке директора (её там нет) — в логе сборки «Failed to create agent…» на каждого
        void CreateNpcs(int from, int to)
        {
            if (prefabs == null || prefabs.Length == 0 || to <= from) return;
            var holder = new GameObject("[NpcPoolSpawn]");
            holder.SetActive(false);
            for (int i = from; i < to; i++)
            {
                var npc = Instantiate(prefabs[i % prefabs.Length], transform.position, Quaternion.identity, holder.transform);
                npc.name = $"NPC_{i:00}_{prefabs[i % prefabs.Length].name}";
                npc.gameObject.SetActive(false);
                npc.transform.SetParent(transform, true);
                npc.Init(_events, seed * 100 + i);
                npc.Attach(this);
                _pool.Push(npc);
            }
            Destroy(holder);
        }

        /// <summary>
        /// Нарастить пул после Init до <paramref name="total"/> NPC (трейлер под куполом: толпа гуще игровой).
        /// Лимит активных не меняет — его задаёт ApplyBudget.
        /// </summary>
        public void GrowPool(int total)
        {
            if (_rng == null) return;
            int have = _active.Count + _pool.Count;
            if (total <= have) return;
            CreateNpcs(have, total);
            poolSize = total;
        }

        /// <summary>
        /// Кат-сцены (трейлер под куполом): заменить точки интереса, продавцов при них и точки прогулки — например, на прилавки зала.
        /// Звать, когда активных NPC нет (ApplyBudget с max 0): занятость точек начинается с нуля.
        /// </summary>
        public void Rebind(Transform[] newPois, StallSeller[] newSellers, Transform[] newWalk)
        {
            pois = newPois ?? System.Array.Empty<Transform>();
            poiSellers = newSellers;
            if (newWalk != null) walkPoints = newWalk;
            _poiIndex.Clear();
            _sellerPois.Clear();
            _occupancy = new int[pois.Length];
            for (int i = 0; i < pois.Length; i++)
            {
                if (pois[i]) _poiIndex[pois[i]] = i;
                if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) _sellerPois.Add(i);
            }
        }

        /// <summary>Добавить места к имеющимся (столы зала под куполом). Звать после Init; занятость прежних мест сохраняется.</summary>
        public void AddPoints(IReadOnlyList<Transform> morePois, IReadOnlyList<StallSeller> moreSellers, IReadOnlyList<Transform> moreWalk)
        {
            int n = pois.Length, total = n + morePois.Count;
            System.Array.Resize(ref pois, total);
            System.Array.Resize(ref _occupancy, total);
            var sellers = new StallSeller[total];
            if (poiSellers != null) System.Array.Copy(poiSellers, sellers, Mathf.Min(poiSellers.Length, n));
            for (int i = n; i < total; i++)
            {
                pois[i] = morePois[i - n];
                sellers[i] = moreSellers != null && i - n < moreSellers.Count ? moreSellers[i - n] : null;
                _poiIndex[pois[i]] = i;
                if (sellers[i]) _sellerPois.Add(i);
            }
            poiSellers = sellers;
            if (moreWalk == null) return;
            int w = walkPoints?.Length ?? 0;
            System.Array.Resize(ref walkPoints, w + moreWalk.Count);
            for (int i = 0; i < moreWalk.Count; i++) walkPoints[w + i] = moreWalk[i];
        }

        /// <summary>Вернуть в пул одного прохожего, для места которого верно условие (остался за стеной, когда игрок ушёл).</summary>
        public bool Recycle(System.Predicate<Vector3> away)
        {
            for (int i = 0; i < _active.Count; i++)
                if (away(_active[i].transform.position)) { Despawn(i); return true; }
            return false;
        }

        /// <summary>Игрок перенёсся (съёмка, кат-сцена): толпу собираем заново вокруг него. Сколько вышло.</summary>
        public int Restock(float minDist)
        {
            Clear();
            return FillNow(minDist);
        }

        /// <summary>Всех прохожих — в пул. Звать до того, как точки интереса исчезнут: уходя, NPC ещё смотрит на свою точку.</summary>
        public void Clear()
        {
            while (_active.Count > 0) Despawn(_active.Count - 1);
        }

        /// <summary>Убрать (в пул) всех активных ближе r к точке — например, чтобы никто не прошёл перед камерой. Сколько убрано.</summary>
        public int DespawnNear(Vector3 center, float r)
        {
            int n = 0;
            for (int i = _active.Count - 1; i >= 0; i--)
                if (Flat(_active[i].transform.position - center) < r) { Despawn(i); n++; }
            return n;
        }

        /// <summary>
        /// Сразу выпустить NPC до maxActive у точек интереса от <paramref name="minDist"/> до activeRadius от игрока
        /// (обычный добор идёт по одному и только издалека). Возвращает, сколько вышло.
        /// </summary>
        public int FillNow(float minDist)
        {
            if (_player == null || _rng == null) return 0;
            _initialFill = false;
            int n = 0;
            while (_active.Count < Cap && SpawnOne(minDist, activeRadius)) n++;
            return n;
        }

        void Update()
        {
            if (_player == null) return;
            if (_initialFill)
            {
                _initialFill = false;
                var hidden = Hidden; Hidden = null;                             // игрок ещё ничего не видел: ставим и в кадр
                for (int i = 0; i < maxActive; i++) SpawnOne(3f, activeRadius); // сразу вокруг игрока
                Hidden = hidden;
            }
            float now = Time.time;
            var pp = _player.position;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var n = _active[i];
                float d = Flat(n.transform.position - pp);
                if (d > despawnRadius) { Despawn(i); continue; }
                n.SetAnimated(d <= animatorDistance);
                if (d <= nearLogicRadius) n.Tick();
                else if (now >= _nextTick[n]) { n.Tick(); _nextTick[n] = now + 1f / farLogicHz; }
            }

            // добор до плотности — по одному, издалека (новые «приходят», а не появляются рядом); если вокруг пусто — чаще
            int cap = Cap;
            if (_active.Count < cap && now >= _nextRefill)
            {
                SpawnOne(20f, activeRadius);
                _nextRefill = now + (_active.Count < cap * 0.6f ? 0.25f : 0.5f);
            }

            if (now >= _nextPairing) { PairChats(now); _nextPairing = now + 1f; }
        }

        bool SpawnOne(float minDist, float maxDist)
        {
            if (_pool.Count == 0 || pois.Length == 0) return false;
            var pp = _player.position;
            int tries = Zone != null ? 40 : 12;
            bool zone = Zone != null && Zone(pp);
            for (int attempt = 0; attempt < tries; attempt++)
            {
                bool street = walkPoints != null && walkPoints.Length > 0 && _rng.NextDouble() < 0.4;
                var poi = street ? walkPoints[_rng.Next(walkPoints.Length)] : pois[_rng.Next(pois.Length)];
                // точки прогулки зала и улицы лежат в одном списке: ищем свою, иначе доля гуляющих по площади падает почти до нуля
                if (street && Zone != null)
                    for (int k = 0; k < 24 && (Zone(poi.position) != zone || Flat(poi.position - pp) > maxDist); k++) poi = walkPoints[_rng.Next(walkPoints.Length)];
                float d = Flat(poi.position - pp);
                if (d < minDist || d > maxDist) continue;
                if (Zone != null && attempt < 34 && Zone(poi.position) != zone) continue;
                if (Hidden != null && attempt < 20 && d < HiddenWithin && !Hidden(poi.position)) continue;   // дальше появление не заметно, а кадр без людей — заметен
                var npc = _pool.Pop();
                npc.transform.position = poi.position;
                npc.gameObject.SetActive(true);
                npc.Respawn(poi.position, (float)_rng.NextDouble() * 360f);
                _active.Add(npc);
                _nextTick[npc] = Time.time + (float)_rng.NextDouble() / farLogicHz;
                return true;
            }
            return false;
        }

        void Despawn(int i)
        {
            var n = _active[i];
            _active.RemoveAt(i);
            n.LeaveActivity(); // освободить место у прилавка и продавца
            n.gameObject.SetActive(false);
            _pool.Push(n);
        }

        void PairChats(float now)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                var a = _active[i];
                if (!a.IsFree || now < a.NextChatAllowed || _rng.NextDouble() > 0.3) continue;
                for (int j = i + 1; j < _active.Count; j++)
                {
                    var b = _active[j];
                    if (!b.IsFree || now < b.NextChatAllowed) continue;
                    if (Flat(a.transform.position - b.transform.position) > 3.5f) continue;
                    float secs = 4f + (float)_rng.NextDouble() * 4f;
                    if (a.TryChat(b, secs) && b.TryChat(a, secs)) TotalChats++;
                    break;
                }
            }
        }

        // ---------------- INpcWorld
        public Transform PickWalkPoint(MarketNpc npc, System.Random rng)
        {
            if (walkPoints == null || walkPoints.Length == 0) return null;
            var p = npc.transform.position;
            for (int k = 0; k < 10; k++)
            {
                var w = walkPoints[rng.Next(walkPoints.Length)];
                float d = Flat(w.position - p);
                if (d > 4f && d < poiSearchRadius) return w;
            }
            return null;
        }

        public Transform PickPoi(MarketNpc npc, System.Random rng)
        {
            Transform best = null;
            int bestOcc = int.MaxValue;
            var p = npc.transform.position;
            // в половине случаев — к прилавку с продавцом (поторговаться), иначе к любому
            bool wantSeller = _sellerPois.Count > 0 && rng.NextDouble() < 0.5;
            for (int k = 0; k < 14; k++)
            {
                int i = wantSeller ? _sellerPois[rng.Next(_sellerPois.Count)] : rng.Next(pois.Length);
                if (Flat(pois[i].position - p) > poiSearchRadius || Flat(pois[i].position - p) < 1.5f) continue;
                if (_occupancy[i] < bestOcc) { bestOcc = _occupancy[i]; best = pois[i]; }
                if (bestOcc == 0) break;
            }
            return best;
        }

        public void OnBrowseStart(MarketNpc npc, Transform poi)
        {
            if (!poi || !_poiIndex.TryGetValue(poi, out int i)) return;
            _occupancy[i]++;
            TotalBrowses++;
            if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) poiSellers[i].Engage(npc.transform);
        }

        public void OnBrowseEnd(MarketNpc npc, Transform poi)
        {
            if (!poi || !_poiIndex.TryGetValue(poi, out int i)) return;
            _occupancy[i] = Mathf.Max(0, _occupancy[i] - 1);
            if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) poiSellers[i].Release();
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
