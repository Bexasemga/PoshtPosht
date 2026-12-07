using System;
using System.Collections.Generic;

namespace Posht.Core.Events
{
    /// <summary>
    /// Лёгкая типизированная шина событий. Не синглтон: экземпляр создаёт composition root (GameBootstrap)
    /// и передаёт тем, кому нужно. События — неизменяемые struct/record'ы (например, CargoSpilled, HaggleFinished).
    /// </summary>
    public sealed class EventBus
    {
        readonly Dictionary<Type, List<Delegate>> _handlers = new();

        public IDisposable Subscribe<T>(Action<T> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            if (!_handlers.TryGetValue(typeof(T), out var list))
                _handlers[typeof(T)] = list = new List<Delegate>();
            list.Add(handler);
            return new Subscription(() => list.Remove(handler));
        }

        public void Publish<T>(T evt)
        {
            if (!_handlers.TryGetValue(typeof(T), out var list) || list.Count == 0) return;
            // Копия: обработчик может отписаться во время рассылки.
            foreach (var d in list.ToArray())
                ((Action<T>)d)(evt);
        }

        public int SubscriberCount<T>() => _handlers.TryGetValue(typeof(T), out var l) ? l.Count : 0;

        sealed class Subscription : IDisposable
        {
            Action _dispose;
            public Subscription(Action dispose) => _dispose = dispose;
            public void Dispose() { _dispose?.Invoke(); _dispose = null; }
        }
    }
}
