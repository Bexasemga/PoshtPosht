using System;
using System.Collections.Generic;
using Posht.Core.Events;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Economy;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Живой базар (плейтест 15.12, п.4):
    /// <list type="bullet">
    /// <item>«Пошт!» — ближние ворчат (узб. + подпись), кто-то роняет покупки;</item>
    /// <item>продавцы зазывают, покупатели торгуются — реплики над головой рядом с игроком;</item>
    /// <item>иногда продавец просит мелочь: отнести дыню соседу по рядам (после первой доставки, вне заказа);</item>
    /// <item>время суток: толпа гуще к обеду, вечером продавцы уходят, ряды закрываются; гул под куполом по толпе.</item>
    /// </list>
    /// У мечети и медресе (<see cref="RespectZone"/>) — тихо.
    /// </summary>
    public sealed class BazaarLife : MonoBehaviour
    {
        readonly struct Line { public readonly string Uz, Ru; public Line(string uz, string ru) { Uz = uz; Ru = ru; } }

        static readonly Line[] PoshtLines =
        {
            new("Voy, sekinroq!", "Ой, потише!"), new("Shoshma, uka!", "Не спеши, ука!"),
            new("Qayoqqa shoshyapsan?", "Куда торопишься?"), new("Ehtiyot bo'l!", "Осторожно!"),
            new("Ha, o'tib ol, o'tib ol…", "Да проезжай уж…"), new("Qulog'im bitdi-ku!", "Оглушил же!"),
        };
        static readonly Line[] OnDrop =
        {
            new("Voy, pomidorlarim!", "Ой, мои помидоры!"), new("Olmalarim tushdi!", "Яблоки рассыпались!"),
            new("Ey, sumkam!", "Эй, моя сумка!"),
        };
        static readonly Line[] Sellers =
        {
            new("Keling, keling! Arzon!", "Подходите! Дёшево!"), new("Qovun shirin, asaldek!", "Дыня сладкая, как мёд!"),
            new("Ko'ring, tatib ko'ring!", "Смотрите, пробуйте!"), new("Narxi joyida, aka!", "Цена хорошая, ака!"),
            new("Yangi uzilgan!", "Только с грядки!"), new("Bugun chegirma!", "Сегодня скидка!"),
        };
        static readonly Line[] Buyers =
        {
            new("Qancha turadi?", "Сколько стоит?"), new("Qimmat-ku!", "Дорого же!"),
            new("Ozgina tushiring!", "Скиньте чуть-чуть!"), new("Assalomu alaykum!", "Здравствуйте!"),
            new("Yaxshimisiz?", "Как поживаете?"), new("Bir kilo bering.", "Дайте килограмм."),
        };
        static readonly Line[] Morning = { new("Ertalab arzon!", "С утра дешевле!"), new("Optomga keling!", "Оптом — сюда!") };
        static readonly Line[] Closing = { new("Yopamiz! Ertaga keling!", "Закрываемся! Приходите завтра!"), new("Bugunga yetar.", "На сегодня хватит.") };

        public static readonly Vector3 DomeCenter = Vector3.zero;
        const float DomeRadius = 36f;

        EventBus _events;
        MobileHud _hud;
        WorldSpeech _speech;
        NpcDirector _crowd;
        Transform _player;
        PlayerCartController _cartCtl;
        ChorsuOrders _orders;
        AudioSource _murmur;
        readonly List<IDisposable> _subs = new();
        readonly System.Random _rng = new(15);
        float _nextChatter, _nextPoshtLine, _nextErrand, _nextClockNote;
        bool _rowsOpen = true;
        Posht.Graphics.StallCovers _covers;
        bool _coversSearched;
        BazaarClock.Part _lastPart = (BazaarClock.Part)(-1);
        Material _dropMat;

        // мелкий заказ: дыня от продавца A продавцу B
        StallSeller _errandFrom, _errandTo;
        CargoItem _errandMelon;
        float _errandUntil;

        public int Lines { get; private set; }
        public int Drops { get; private set; }
        public int ErrandsDone { get; private set; }
        public bool RowsOpen => _rowsOpen;
        public WorldSpeech Speech => _speech;

        public static BazaarLife Install(EventBus events, MobileHud hud, Camera cam, NpcDirector crowd, Transform player,
                                         PlayerCartController cartCtl, ChorsuOrders orders)
        {
            if (!hud || !cam) return null;
            var b = new GameObject("[BazaarLife]").AddComponent<BazaarLife>();
            b._events = events; b._hud = hud; b._crowd = crowd; b._player = player; b._cartCtl = cartCtl; b._orders = orders;
            b._speech = WorldSpeech.Create(hud, cam);
            b._subs.Add(events.Subscribe<PoshtShouted>(b.OnPosht));
            b._nextChatter = Time.time + 4f;
            b._nextErrand = Time.time + 60f;
            b.MakeMurmur();
            return b;
        }

        void OnDestroy() { foreach (var s in _subs) s.Dispose(); }

        Line Pick(Line[] a) => a[_rng.Next(a.Length)];

        // ---------------------------------------------------------------- «Пошт!»

        void OnPosht(PoshtShouted e)
        {
            if (RespectZone.Contains(e.Position) || !_crowd) return;
            // ближние ворчат (1–2 человека), ближайший может уронить покупки
            MarketNpc nearest = null, second = null; float d1 = float.MaxValue, d2 = float.MaxValue;
            foreach (var n in _crowd.Active)
            {
                if (!n || !n.isActiveAndEnabled) continue;
                float d = (n.transform.position - e.Position).sqrMagnitude;
                if (d > e.Radius * e.Radius) continue;
                if (d < d1) { second = nearest; d2 = d1; nearest = n; d1 = d; }
                else if (d < d2) { second = n; d2 = d; }
            }
            if (!nearest || Time.time < _nextPoshtLine) return;
            _nextPoshtLine = Time.time + 1.2f;
            bool drop = d1 < 16f && _rng.NextDouble() < 0.35;
            if (drop) { DropShopping(nearest.transform); Say(nearest.transform, Pick(OnDrop), 2.6f); }
            else Say(nearest.transform, Pick(PoshtLines), 2.4f);
            if (second && _rng.NextDouble() < 0.5) Say(second.transform, Pick(PoshtLines), 2.2f);
        }

        void DropShopping(Transform who)
        {
            Drops++;
            if (!_dropMat)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                _dropMat = new Material(sh) { color = new Color(0.85f, 0.16f, 0.1f) };
            }
            int n = 3 + _rng.Next(3);
            for (int i = 0; i < n; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Dropped_Tomato";
                go.transform.localScale = Vector3.one * 0.11f;
                go.transform.position = who.position + Vector3.up * 0.9f + who.right * 0.25f + UnityEngine.Random.insideUnitSphere * 0.1f;
                go.GetComponent<MeshRenderer>().sharedMaterial = _dropMat;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.15f;
                rb.linearVelocity = (who.right + UnityEngine.Random.insideUnitSphere * 0.8f) * 1.2f + Vector3.up;
                Destroy(go, 12f);
            }
        }

        // ---------------------------------------------------------------- реплики

        void Say(Transform who, Line l, float sec)
        {
            if (!who || RespectZone.Contains(who.position)) return;
            _speech.Say(who, l.Uz, l.Ru, sec);
            Lines++;
        }

        void Chatter()
        {
            float minutes = _hud.GameMinutes;
            var part = BazaarClock.PartOf(minutes);
            // продавец рядом (60 %) или покупатель из толпы
            if (_rowsOpen && _crowd && _crowd.poiSellers != null && _rng.NextDouble() < 0.6)
            {
                var s = Nearest(_crowd.poiSellers, 16f, s0 => s0 && s0.isActiveAndEnabled && !_speech.IsSaying(s0.transform));
                if (s)
                {
                    var pool = part == BazaarClock.Part.Morning && _rng.NextDouble() < 0.4 ? Morning
                             : part == BazaarClock.Part.Evening && _rng.NextDouble() < 0.5 ? Closing : Sellers;
                    Say(s.transform, Pick(pool), 3f);
                    return;
                }
            }
            if (!_crowd) return;
            MarketNpc best = null; float bd = 14f * 14f;
            foreach (var n in _crowd.Active)
            {
                if (!n || !n.isActiveAndEnabled || _speech.IsSaying(n.transform)) continue;
                float d = (n.transform.position - _player.position).sqrMagnitude;
                if (d < bd && d > 4f && _rng.NextDouble() < 0.5) { bd = d; best = n; }
            }
            if (best) Say(best.transform, Pick(Buyers), 2.6f);
        }

        T Nearest<T>(T[] arr, float within, Func<T, bool> ok) where T : Component
        {
            T best = null; float bd = within * within;
            foreach (var x in arr)
            {
                if (!ok(x)) continue;
                float d = (x.transform.position - _player.position).sqrMagnitude;
                if (d < bd) { bd = d; best = x; }
            }
            return best;
        }

        // ---------------------------------------------------------------- мелкий заказ

        void TryOfferErrand()
        {
            _nextErrand = Time.time + 90f + (float)_rng.NextDouble() * 60f;
            if (!_rowsOpen || !_crowd || _crowd.poiSellers == null || _orders == null) return;
            if (_orders.State == ChorsuOrders.Phase.Active || _orders.Progress == null || _orders.Progress.Completed < 1) return;
            if (_cartCtl && (_cartCtl.IsHarnessed || _cartCtl.Carried)) return;
            var from = Nearest(_crowd.poiSellers, 12f, s => s && s.isActiveAndEnabled);
            if (!from) return;
            // получатель — продавец в 15–45 м от первого
            StallSeller to = null; float best = float.MaxValue;
            foreach (var s in _crowd.poiSellers)
            {
                if (!s || s == from || !s.isActiveAndEnabled) continue;
                float d = Vector3.Distance(s.transform.position, from.transform.position);
                if (d < 15f || d > 45f) continue;
                float score = Mathf.Abs(d - 25f) + (float)_rng.NextDouble() * 6f;
                if (score < best) { best = score; to = s; }
            }
            if (!to) return;
            _errandFrom = from; _errandTo = to; _errandUntil = Time.time + 120f;
            var go = new GameObject("Errand_Melon");
            go.transform.position = from.transform.position + from.transform.forward * 0.9f + Vector3.up * 0.3f;
            _errandMelon = CargoFactory.BuildMelon(go);
            _errandMelon.Init(_events);
            _errandMelon.Release(go.transform.position, Quaternion.identity, placedByPlayer: true);
            Say(from.transform, new Line("Uka, bu qovunni qo'shnimga olib bor!", "Ука, отнеси эту дыню соседу!"), 5f);
            _events?.Publish(new HintMessage("Мелкий заказ: отнеси дыню продавцу (ромб на карте) — 3 000 сум"));
            _hud.SetMapTarget(to.transform.position);
        }

        void UpdateErrand()
        {
            if (!_errandTo) return;
            if (!_errandMelon || Time.time > _errandUntil || _errandMelon.IsSpilled || _orders.State == ChorsuOrders.Phase.Active)
            {
                if (_errandMelon && _errandMelon.IsSpilled) Say(_errandTo.transform, new Line("Eh, ezilib ketdi…", "Эх, разбилась…"), 3f);
                EndErrand(false);
                return;
            }
            if (!_speech.IsSaying(_errandTo.transform)) _speech.Say(_errandTo.transform, "Shu yerga!", "Сюда!", 1.5f);
            if (Vector3.Distance(_errandMelon.transform.position, _errandTo.transform.position) < 2.6f && !_errandMelon.IsCarried)
                EndErrand(true);
            else if (_errandMelon.IsCarried && Vector3.Distance(_player.position, _errandTo.transform.position) < 2.2f)
                EndErrand(true);
        }

        void EndErrand(bool ok)
        {
            if (ok)
            {
                ErrandsDone++;
                _orders.Progress.AddMoney(3000);
                Say(_errandTo.transform, new Line("Rahmat, uka! Mana, ol.", "Спасибо, ука! Держи."), 3f);
                _events?.Publish(new HintMessage("+3 000 сум за мелкий заказ"));
            }
            if (_errandMelon)
            {
                if (_errandMelon.IsCarried && _cartCtl) _cartCtl.DropCarried();
                Destroy(_errandMelon.gameObject);
            }
            _errandMelon = null; _errandFrom = _errandTo = null;
            if (_orders.State != ChorsuOrders.Phase.Active) _hud.SetMapTarget(null);
        }

        // ---------------------------------------------------------------- время суток

        void UpdateClock()
        {
            float minutes = _hud.GameMinutes;
            if (_crowd)
            {
                _crowd.maxActive = Mathf.Min(_crowd.BudgetMax, Mathf.Max(4, Mathf.RoundToInt(_crowd.BudgetMax * BazaarClock.CrowdFactor(minutes))));
            }
            bool open = BazaarClock.RowsOpen(minutes);
            if (!_coversSearched)
            {   // вечернее закрытие рядов: брезент на прилавках (ищем один раз, как инсталлер)
                _coversSearched = true;
                _covers = FindAnyObjectByType<Posht.Graphics.StallCovers>();
                if (_covers) _covers.SetShare(BazaarClock.Covered(minutes), true);
            }
            if (_covers) _covers.SetShare(BazaarClock.Covered(minutes));
            if (open != _rowsOpen)
            {
                _rowsOpen = open;
                if (_crowd && _crowd.poiSellers != null)
                    foreach (var s in _crowd.poiSellers)
                        if (s)
                        {
                            if (!open && (s.transform.position - _player.position).sqrMagnitude < 400f) Say(s.transform, Pick(Closing), 3f);
                            s.gameObject.SetActive(open);
                        }
                _events?.Publish(new HintMessage(open ? "Ряды открылись" : "Ряды закрылись до утра"));
            }
            var part = BazaarClock.PartOf(minutes);
            if (part != _lastPart)
            {
                bool first = (int)_lastPart < 0;
                _lastPart = part;
                var note = BazaarClock.Note(minutes);
                if (!first && note != null) _events?.Publish(new HintMessage(note));
            }
            if (_murmur)
            {
                float inside = Mathf.Clamp01(1f - (Vector3.Distance(_player.position, DomeCenter) - DomeRadius) / 30f);
                _murmur.volume = Mathf.Lerp(0.05f, 0.42f, inside) * BazaarClock.CrowdFactor(minutes) * (_rowsOpen ? 1f : 0.35f) * (RealSounds.Current ? 0.35f : 1f);   // под живой записью — только подклад
                _murmur.transform.position = _player.position + Vector3.up * 2f;
            }
        }

        // ---------------------------------------------------------------- гул толпы

        /// <summary>Процедурный гомон: шумовые полосы голосов с «слоговой» огибающей 3–7 Гц, петля 6 с.</summary>
        void MakeMurmur()
        {
            const int rate = 22050; const float len = 6f;
            int n = (int)(rate * len);
            var data = new float[n];
            var rng = new System.Random(3);
            for (int v = 0; v < 14; v++)
            {
                float f0 = 160f + (float)rng.NextDouble() * 260f;  // «формантная» полоса голоса
                float syl = 3f + (float)rng.NextDouble() * 4f;       // слоги в секунду (целое число циклов на петлю)
                syl = Mathf.Round(syl * len) / len;
                float ph = (float)rng.NextDouble() * 6.28f, gain = 0.05f + (float)rng.NextDouble() * 0.05f;
                float lp = 0f, bp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / rate;
                    float noise = (float)rng.NextDouble() * 2f - 1f;
                    // простой полосовой фильтр (два однополюсных)
                    float a = 2f * Mathf.PI * f0 / rate;
                    lp += a * (noise - lp);
                    bp += a * 0.5f * (lp - bp);
                    float env = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * syl * t + ph));
                    env *= env;
                    float pitch = Mathf.Sin(2f * Mathf.PI * (f0 * 0.6f) * t + ph) * 0.25f;
                    data[i] += (lp - bp + pitch * lp) * env * gain * 6f;
                }
            }
            float max = 0f; foreach (var x in data) max = Mathf.Max(max, Mathf.Abs(x));
            if (max > 0f) for (int i = 0; i < n; i++) data[i] = data[i] / max * 0.6f;
            // стык петли: короткий кроссфейд
            int fade = rate / 10;
            for (int i = 0; i < fade; i++) { float k = (float)i / fade; data[i] = data[i] * k + data[n - fade + i] * (1f - k); }
            var clip = AudioClip.Create("bazaar_murmur", n - fade, 1, rate, false);
            var trimmed = new float[n - fade]; Array.Copy(data, trimmed, n - fade);
            clip.SetData(trimmed, 0);
            var go = new GameObject("BazaarMurmur");
            go.transform.SetParent(transform, false);
            _murmur = go.AddComponent<AudioSource>();
            _murmur.clip = clip; _murmur.loop = true; _murmur.spatialBlend = 0f; _murmur.volume = 0f;
            _murmur.Play();
        }

        void Update()
        {
            if (Time.time >= _nextClockNote) { _nextClockNote = Time.time + 1f; UpdateClock(); }
            if (Time.time >= _nextChatter)
            {
                float crowd = BazaarClock.CrowdFactor(_hud.GameMinutes);
                _nextChatter = Time.time + Mathf.Lerp(7f, 2.5f, crowd) + (float)_rng.NextDouble() * 2f;
                Chatter();
            }
            if (Time.time >= _nextErrand && !_errandTo) TryOfferErrand();
            UpdateErrand();
        }
    }
}
