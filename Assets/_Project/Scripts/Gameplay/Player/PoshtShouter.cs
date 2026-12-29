using Posht.Core;
using Posht.Core.Events;
using UnityEngine;

namespace Posht.Gameplay.Player
{
    /// <summary>
    /// Крик «Пошт!»: NPC в радиусе оборачиваются и уступают дорогу (их реакция — в модуле NPC по событию PoshtShouted).
    /// Кулдаун, чтобы не спамить.
    /// </summary>
    public sealed class PoshtShouter : MonoBehaviour
    {
        public float radius = 6f;
        public float cooldownSeconds = 2.5f;

        EventBus _events;
        Cooldown _cooldown;

        public float CooldownRemaining => _cooldown?.Remaining(Time.time) ?? 0f;

        public void Init(EventBus events) => _events = events;

        void Awake() => _cooldown = new Cooldown(cooldownSeconds);

        public bool TryShout()
        {
            if (!_cooldown.TryTrigger(Time.time)) return false;
            _events?.Publish(new PoshtShouted(transform.position, transform.forward, radius, voice: true));
            return true;
        }
    }
}
