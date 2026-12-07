using NUnit.Framework;
using Posht.Core.Events;

namespace Posht.Tests
{
    public class EventBusTests
    {
        readonly struct Ping { public readonly int Value; public Ping(int v) => Value = v; }
        readonly struct Other { }

        [Test]
        public void Publish_DeliversToSubscribersOfThatTypeOnly()
        {
            var bus = new EventBus();
            int got = 0, other = 0;
            bus.Subscribe<Ping>(p => got += p.Value);
            bus.Subscribe<Other>(_ => other++);

            bus.Publish(new Ping(5));

            Assert.AreEqual(5, got);
            Assert.AreEqual(0, other);
        }

        [Test]
        public void Dispose_Unsubscribes()
        {
            var bus = new EventBus();
            int got = 0;
            var sub = bus.Subscribe<Ping>(_ => got++);
            sub.Dispose();
            sub.Dispose(); // повторный Dispose безопасен

            bus.Publish(new Ping(1));

            Assert.AreEqual(0, got);
            Assert.AreEqual(0, bus.SubscriberCount<Ping>());
        }

        [Test]
        public void Publish_WithoutSubscribers_DoesNothing()
        {
            Assert.DoesNotThrow(() => new EventBus().Publish(new Ping(1)));
        }

        [Test]
        public void Handler_CanUnsubscribeDuringPublish()
        {
            var bus = new EventBus();
            int a = 0, b = 0;
            System.IDisposable subA = null;
            subA = bus.Subscribe<Ping>(_ => { a++; subA.Dispose(); });
            bus.Subscribe<Ping>(_ => b++);

            bus.Publish(new Ping(1));
            bus.Publish(new Ping(1));

            Assert.AreEqual(1, a);
            Assert.AreEqual(2, b);
        }
    }
}
