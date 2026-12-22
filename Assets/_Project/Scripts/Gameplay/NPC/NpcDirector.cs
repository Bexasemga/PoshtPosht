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
        StallSeller[] _sellers;                                // продавец при точке; poiSellers — только базар: по нему выдают поручения
        int[] _occupancy;
        Transform _player;
        System.Random _rng;
        float _nextRefill, _nextPairing;

        /// <summary>Во сколько раз толпа больше обычной: под куполом тесно, на улице просторно (HallDressing).</summary>
        public float Boost { get; set; } = 1f;
        /// <summary>Часть базара, отгороженная стеной (зал под куполом): новые прохожие выходят там же, где игрок, а не за стеной.</summary>
        public System.Func<Vector3, bool> Zone { get => _zone; set { _zone = value; _sorted = false; } }
        /// <summary>Доля толпы по другую сторону стены от игрока: у портала за порогом уже должно быть людно (HallDressing).</summary>
        public float Beyond { get; set; }
        /// <summary>Точку сейчас не видно: сначала пробуем выпустить прохожего там, чтобы он не возник на глазах.</summary>
        public System.Func<Vector3, bool> Hidden { get; set; }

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
            _sorted = false;
            _occupancy = new int[pois.Length];
            for (int i = 0; i < pois.Length; i++)
            {
                _poiIndex[pois[i]] = i;
                if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) _sellerPois.Add(i);
            }
            _sellers = poiSellers;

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
            _sorted = false;
            _poiIndex.Clear();
            _sellerPois.Clear();
            _occupancy = new int[pois.Length];
            for (int i = 0; i < pois.Length; i++)
            {
                if (pois[i]) _poiIndex[pois[i]] = i;
                if (poiSellers != null && i < poiSellers.Length && poiSellers[i]) _sellerPois.Add(i);
            }
            _sellers = poiSellers;
        }

        /// <summary>Добавить места к имеющимся (столы зала под куполом). Звать после Init; занятость прежних мест сохраняется.</summary>
        public void AddPoints(IReadOnlyList<Transform> morePois, IReadOnlyList<StallSeller> moreSellers, IReadOnlyList<Transform> moreWalk)
        {
            _sorted = false;
            int n = pois.Length, total = n + morePois.Count;
            System.Array.Resize(ref pois, total);
            System.Array.Resize(ref _occupancy, total);
            var sellers = new StallSeller[total];
            if (_sellers != null) System.Array.Copy(_sellers, sellers, Mathf.Min(_sellers.Length, n));
            for (int i = n; i < total; i++)
            {
                pois[i] = morePois[i - n];
                sellers[i] = moreSellers != null && i - n < moreSellers.Count ? moreSellers[i - n] : null;
                _poiIndex[pois[i]] = i;
                if (sellers[i]) _sellerPois.Add(i);
            }
            _sellers = sellers;
            if (moreWalk == null) return;
            int w = walkPoints?.Length ?? 0;
            System.Array.Resize(ref walkPoints, w + moreWalk.Count);
            for (int i = 0; i < moreWalk.Count; i++) walkPoints[w + i] = moreWalk[i];
        }

        /// <summary>
        /// Вернуть в пул одного прохожего, которого не видно: лишнего за стеной, а если там не хватает и свободных нет — своего.
        /// Выйдет он заново там, где людей мало.
        /// </summary>
        public bool Rebalance(System.Predicate<Vector3> unseen)
        {
            if (_zone == null || _player == null) return false;
            var (have, want) = Across();
            bool extra = have > want;
            if (!extra && (have == want || _active.Count < Cap)) return false;
            bool mine = Walled(_player.position);
            for (int i = 0; i < _active.Count; i++)
            {
                var p = _active[i].transform.position;
                bool across = Walled(p) != mine;
                if (across != extra || !unseen(p)) continue;
                Despawn(i);
                return true;
            }
            return false;
        }

        /// <summary>Сколько прохожих по другую сторону стены от игрока и сколько их там нужно (<see cref="Beyond"/>).</summary>
        public (int have, int want) Across()
        {
            if (_zone == null || _player == null) return (0, 0);
            bool mine = Walled(_player.position);
            int have = 0;
            foreach (var n in _active) if (Walled(n.transform.position) != mine) have++;
            return (have, Mathf.RoundToInt(Cap * Beyond));
        }

        /// <summary>Игрок перенёсся (съёмка, кат-сцена): толпу собираем заново вокруг него. Сколько вышло.</summary>
        public int Restock(float minDist)
        {
            Clear();
            return Fill(minDist, Place.Ahead);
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
        public int FillNow(float minDist) => Fill(minDist, Place.Anywhere);

        int Fill(float minDist, Place place)
        {
            if (_player == null || _rng == null) return 0;
            _initialFill = false;
            int n = 0;
            for (int left = Cap - _active.Count; left > 0; left--) if (SpawnOne(minDist, activeRadius, place)) n++;
            return n;
        }

        void Update()
        {
            if (_player == null) return;
            if (_initialFill) Fill(3f, Place.Ahead);   // сразу вокруг игрока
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
                SpawnOne(20f, activeRadius, Place.Unseen);
                _nextRefill = now + (Beyond > 0f ? 0.15f : _active.Count < cap * 0.6f ? 0.25f : 0.5f);   // у портала толпа делится — быстрее
            }

            if (now >= _nextPairing) { PairChats(now); _nextPairing = now + 1f; }
        }

        /// <summary>
        /// Где выпустить прохожего. Unseen — добор на ходу: там, где игрок не увидит, как он возник. Anywhere — толпу ставят разом.
        /// Ahead — тоже разом, но больше людей перед игроком: иначе первый кадр игры зависел от удачи с <see cref="seed"/>.
        /// </summary>
        enum Place { Unseen, Anywhere, Ahead }

        bool SpawnOne(float minDist, float maxDist, Place place)
        {
            if (_pool.Count == 0 || pois.Length == 0) return false;
            bool mine = Walled(_player.position);
            var (have, want) = Across();
            return (have < want && SpawnAt(SideOf(!mine), minDist, maxDist, place)) || SpawnAt(SideOf(mine), minDist, maxDist, place);
        }

        bool SpawnAt(Side side, float minDist, float maxDist, Place place)
        {
            var pp = _player.position;
            int tries = Hidden != null ? 32 : 12;
            for (int attempt = 0; attempt < tries; attempt++)
            {
                bool street = side.Walk.Count > 0 && _rng.NextDouble() < 0.4;
                if (!street && side.Pois.Count == 0) continue;
                var poi = street ? side.Walk[_rng.Next(side.Walk.Count)] : pois[side.Pois[_rng.Next(side.Pois.Count)]];
                float d = Flat(poi.position - pp);
                if (d < minDist || d > maxDist) continue;
                if (place == Place.Ahead && Vector3.Dot(_player.forward, (poi.position - pp).normalized) < 0.6f && _rng.NextDouble() < 0.6) continue;
                // вдали прохожий мал и может выйти на виду — иначе перед бегущим игроком базар пустел бы
                if (place == Place.Unseen && Hidden != null && attempt < 20 && d < 35f && !Hidden(poi.position)) continue;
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
            var p = npc.transform.position;
            var walk = Choose(p).Walk;
            for (int k = 0; k < 10 && walk.Count > 0; k++)
            {
                var w = walk[rng.Next(walk.Count)];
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
            var side = Choose(p);
            // в половине случаев — к прилавку с продавцом (поторговаться), иначе к любому
            var from = side.Sellers.Count > 0 && rng.NextDouble() < 0.5 ? side.Sellers : side.Pois;
            for (int k = 0; k < 14 && from.Count > 0; k++)
            {
                int i = from[rng.Next(from.Count)];
                if (Flat(pois[i].position - p) > poiSearchRadius || Flat(pois[i].position - p) < 1.5f) continue;
                if (_occupancy[i] < bestOcc) { bestOcc = _occupancy[i]; best = pois[i]; }
                if (bestOcc == 0) break;
            }
            return best;
        }

        // ---------------- стороны стены
        /// <summary>
        /// Места по одну сторону стены (<see cref="Zone"/>). Списки раздельные, а не общий с отсевом: у зала дорожек вчетверо
        /// больше, чем на площади, и в общем списке люди с дорожек площади уходили к рядам на её краю — перед порталом пустело.
        /// </summary>
        sealed class Side
        {
            public readonly List<int> Pois = new(), Sellers = new();
            public readonly List<Transform> Walk = new();
        }

        const double CrossChance = 0.05;                       // изредка идут сквозь портал — с площади в зал и обратно
        readonly Side _open = new(), _walled = new();
        System.Random _crossRng;                               // свой: улица без зала тратит ровно те же случайные числа, что и раньше
        System.Func<Vector3, bool> _zone;
        bool _sorted;

        bool Walled(Vector3 p) => _zone != null && _zone(p);

        Side SideOf(bool walled)
        {
            if (!_sorted)
            {
                _sorted = true;
                foreach (var s in new[] { _open, _walled }) { s.Pois.Clear(); s.Sellers.Clear(); s.Walk.Clear(); }
                for (int i = 0; i < pois.Length; i++) if (pois[i]) (Walled(pois[i].position) ? _walled : _open).Pois.Add(i);
                foreach (int i in _sellerPois) if (pois[i]) (Walled(pois[i].position) ? _walled : _open).Sellers.Add(i);
                if (walkPoints != null) foreach (var w in walkPoints) if (w) (Walled(w.position) ? _walled : _open).Walk.Add(w);
            }
            return walled ? _walled : _open;
        }

        Side Choose(Vector3 p)
        {
            bool walled = Walled(p);
            if (_zone != null && (_crossRng ??= new System.Random(seed + 1)).NextDouble() < CrossChance) walled = !walled;
            return SideOf(walled);
        }

        public void OnBrowseStart(MarketNpc npc, Transform poi)
        {
            if (!poi || !_poiIndex.TryGetValue(poi, out int i)) return;
            _occupancy[i]++;
            TotalBrowses++;
            if (_sellers != null && i < _sellers.Length && _sellers[i]) _sellers[i].Engage(npc.transform);
        }

        public void OnBrowseEnd(MarketNpc npc, Transform poi)
        {
            if (!poi || !_poiIndex.TryGetValue(poi, out int i)) return;
            _occupancy[i] = Mathf.Max(0, _occupancy[i] - 1);
            if (_sellers != null && i < _sellers.Length && _sellers[i]) _sellers[i].Release();
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
