using Posht.Audio;
using Posht.Core.Events;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Праздники на площади по часам: утром сумаляк (Навруз), днём музыканты играют для прохожих, под вечер общий плов, вечером свадьба с карнаями и танцами.
    /// Декорации и люди — «[Festival]» из генератора (дети Navruz, Music, Plov, Wedding); здесь смена, музыка и объявления.
    /// Танцоров, жениха и невесту ставит <see cref="FestivalCast"/>.
    /// </summary>
    public sealed class Festival : MonoBehaviour
    {
        public enum Kind { None, Navruz, Music, Plov, Wedding, Melons, Harvest, NewYear }

        MobileHud _hud; EventBus _events; Transform _player;
        /// <summary>Восьмая каждой мелодии, с: по ней шагают танцоры и бьёт дойрист. Те же числа — в SoundScripts/music.swift.</summary>
        public const float DoiraStep = 0.21f, RubabStep = 0.24f, WeddingStep = 0.17f;

        SoundLoop _music; string _tune;
        float _next;
        bool _told;

        public FestivalCast Cast { get; private set; }

        public static Festival Current { get; private set; }
        public Kind Now { get; private set; } = (Kind)(-1);
        public bool IsPlaying => Now > Kind.None;
        /// <summary>Идёт праздник этого времени года: Навруз, праздник дыни, урожай, Новый год.</summary>
        public bool OfSeason => Now is Kind.Navruz or Kind.Melons or Kind.Harvest or Kind.NewYear;
        Fireworks _salute;

        public static Festival Install(MobileHud hud, EventBus events, Transform player, Camera cam, Atmosphere atm)
        {
            var g = GameObject.Find("[Festival]");
            if (!g) return null;
            var f = g.AddComponent<Festival>();
            f._hud = hud; f._events = events; f._player = player;
            f.Cast = FestivalCast.Install(g, cam, atm);              // до первого показа: группы ещё выключены
            Current = f;
            f.Set(At(hud.GameMinutes));
            return f;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        /// <summary>По календарю у каждого сезона свой праздник; без календаря — все по кругу за день, как раньше.</summary>
        public static Kind At(float min)
        {
            if (!Seasons.ByCalendar) return Daily(min);
            return Seasons.Now switch
            {
                Season.Spring => Daily(min),
                Season.Summer => min is >= 11f * 60 and < 16f * 60 ? Kind.Melons : min < 8.5f * 60 ? Kind.None : Daily(min),
                Season.Autumn => min is >= 14f * 60 and < 18.5f * 60 ? Kind.Harvest : min < 8.5f * 60 ? Kind.None : Daily(min),
                _ => min >= 18f * 60 ? Kind.NewYear : min < 8.5f * 60 ? Kind.None : Daily(min),
            };
        }

        /// <summary>Группа сцены, которая играет этот праздник.</summary>
        static Kind Stage(Kind k) => k switch { Kind.Melons => Kind.Music, Kind.Harvest => Kind.Plov, Kind.NewYear => Kind.Music, _ => k };

        static Kind Daily(float min) => min switch
        {
            < 8.5f * 60 => Kind.Navruz,
            < 11f * 60 => Kind.None,
            < 16f * 60 => Kind.Music,
            < 18.5f * 60 => Kind.Plov,
            < 22f * 60 => Kind.Wedding,
            _ => Kind.None,
        };

        void Set(Kind k)
        {
            if (k == Now) return;
            bool first = (int)Now < 0; Now = k; _told = false;
            foreach (Transform c in transform) c.gameObject.SetActive(c.name == Stage(k).ToString());
            var (tune, step) = k switch
            {
                Kind.Wedding => ("mus_wedding", WeddingStep), Kind.Navruz => ("mus_doira", DoiraStep), Kind.Music or Kind.Melons or Kind.NewYear or Kind.Plov or Kind.Harvest => ("mus_rubab", RubabStep), _ => (null, RubabStep),
            };
            _tune = tune; Cast.Follow(3f * step);                                                                          // 6/8: доля — три восьмых
            _music?.Stop(1.4f); _music = null; if (_tune == null) return;
            // музыка идёт от самих музыкантов, а дойрист бьёт в такт записи
            var at = Vector3.zero; int n = 0; foreach (var p in GetComponentsInChildren<Performer>()) if (p.play != Performer.Play.Stir) { at += transform.InverseTransformPoint(p.transform.position); n++; p.beat = 2f * step; p.Clock = () => _music?.Position ?? 0f; }
            at = (n > 0 ? at / n : Vector3.zero) + Vector3.up * 1.4f; Cast.Music = _music = Sound.Loop(_tune, transform, at, k == Kind.Wedding ? 1f : 0.85f); _music.Fade = 1.5f;
            if (!first && k is Kind.Wedding or Kind.Harvest or Kind.Navruz) Sound.Play("karnay_call", transform.TransformPoint(at));
        }

        /// <summary>Ночь на 1 января: салют только сегодня, в остальные зимние вечера у арчи ярмарка.</summary>
        static bool Eve => Posht.Graphics.YearCycle.Date(Posht.Graphics.Seasons.Day, Posht.Graphics.Seasons.Length).day == 31;

        void Update()
        {
            if (Now == Kind.NewYear && Eve && _hud.GameMinutes > 20f * 60f && _hud.GameMinutes < 22f * 60f)
            {
                if (!_salute) _salute = Fireworks.Create(transform);
                _salute.Tick();
            }
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            Set(At(_hud.GameMinutes));
            if (_told || Now <= Kind.None || AutoRun.On || (_player.position - transform.position).sqrMagnitude > 45f * 45f) return;
            _told = true;
            _events.Publish(new HintMessage(Now switch
            {
                Kind.Navruz => "На площади варят сумаляк", Kind.Music => "Музыканты играют на площади",
                Kind.Melons => "На площади праздник дыни!", Kind.Harvest => "Праздник урожая: на площади плов", Kind.NewYear => Eve ? "Новый год у арчи! В восемь вечера салют" : "Новогодняя ярмарка у арчи",
                Kind.Plov => "Общий плов на площади — подходи!", _ => "На площади свадьба! Слышишь карнаи?",
            }));
        }
    }
}
