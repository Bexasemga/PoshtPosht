using System;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.World;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Реплики толпы (ночь Ф9, п.5): задел прохожего тачкой, ишаком или плечом — он ворчит (бабл над героем).
    /// Не чаще раза в 2.5 с; у мечети и медресе (<see cref="RespectZone"/>) — молчат.
    /// </summary>
    public sealed class CrowdLines : MonoBehaviour
    {
        static readonly string[] ByCart =
        {
            "Э, ука, смотри куда катишь!",
            "Вой-бў, ногу отдавил!",
            "Аста-аста, джигит, базар не убежит!",
            "Тачку тормози, тут люди!",
            "Ой, мои пакеты!",
            "Права на тачку где брал?",
        };
        static readonly string[] ByFoot =
        {
            "Осторожней, ука!",
            "Э, глаза дома забыл?",
            "Толкаться — не по-нашему!",
            "Мир тесен, а базар ещё теснее…",
        };

        MobileHud _hud;
        IDisposable _sub;
        float _next;
        readonly System.Random _rng = new(7);

        public int Said { get; private set; }
        public int Silenced { get; private set; }
        public string LastLine { get; private set; }

        public static CrowdLines Install(EventBus events, MobileHud hud)
        {
            var c = new GameObject("[CrowdLines]").AddComponent<CrowdLines>();
            c._hud = hud;
            c._sub = events.Subscribe<CrowdBumped>(c.OnBump);
            return c;
        }

        void OnDestroy() => _sub?.Dispose();

        void OnBump(CrowdBumped e) => Hear(e);

        /// <summary>Реакция на толчок (публично — для smoke).</summary>
        public void Hear(CrowdBumped e)
        {
            if (RespectZone.Contains(e.Position)) { Silenced++; return; }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2.5f;
            var arr = e.ByVehicle ? ByCart : ByFoot;
            LastLine = arr[_rng.Next(arr.Length)];
            Said++;
            if (_hud) _hud.ShowBubble(LastLine, 2f);
        }
    }
}
