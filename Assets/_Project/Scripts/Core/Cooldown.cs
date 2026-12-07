namespace Posht.Core
{
    /// <summary>Кулдаун на чистом C#: время передаётся снаружи (детерминированно, тестируемо).</summary>
    public sealed class Cooldown
    {
        public float Duration { get; }
        float _readyAt = float.NegativeInfinity;

        public Cooldown(float duration) => Duration = duration;

        public bool IsReady(float now) => now >= _readyAt;
        public float Remaining(float now) => now >= _readyAt ? 0f : _readyAt - now;

        /// <summary>Если готов — запускает и возвращает true.</summary>
        public bool TryTrigger(float now)
        {
            if (!IsReady(now)) return false;
            _readyAt = now + Duration;
            return true;
        }

        public void Reset() => _readyAt = float.NegativeInfinity;
    }
}
