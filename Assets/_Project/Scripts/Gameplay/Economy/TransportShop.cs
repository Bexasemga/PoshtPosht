namespace Posht.Gameplay.Economy
{
    /// <summary>Товар лавки транспорта: что, сколько стоит, с какого уровня, что нужно иметь до этого.</summary>
    public sealed class ShopEntry
    {
        public OwnedTransport Transport;
        public string Name;
        public string Blurb;
        public int Price;
        public int MinLevel;
        /// <summary>Что нужно купить раньше (арава — только к своему ишаку). null — ничего.</summary>
        public OwnedTransport? Requires;
    }

    /// <summary>
    /// Покупка транспорта за деньги (GAME_DESIGN v0.2, 1.3): ишак → арава (ишак с тележкой) → микровэн «Карвон» с 10-го уровня.
    /// Цены — стартовые для баланса: ишак ≈ 8–10 хороших доставок тачкой после обучения, арава ≈ 15 доставок ишаком, Карвон ≈ 25 доставок аравой.
    /// Чистый C#: проверка и списание, без UI.
    /// </summary>
    public static class TransportShop
    {
        public static readonly ShopEntry[] Catalog =
        {
            new() { Transport = OwnedTransport.Donkey, Name = "Ишак", Price = 250_000, MinLevel = 3,
                    Blurb = "Быстрее тачки, хурджун на 4 места. Капризный — следи за тактом." },
            new() { Transport = OwnedTransport.Arava, Name = "Арава", Price = 700_000, MinLevel = 7, Requires = OwnedTransport.Donkey,
                    Blurb = "Тележка к твоему ишаку: 12 мест вместо 4. Медленнее на поворотах." },
            new() { Transport = OwnedTransport.Van, Name = "Микровэн «Карвон»", Price = 2_000_000, MinLevel = 10,
                    Blurb = "Крупные заказы по улицам вокруг базара: 20 мешков за раз. В ряды не заедет." },
        };

        public static ShopEntry Get(OwnedTransport t)
        {
            foreach (var e in Catalog) if (e.Transport == t) return e;
            return null;
        }

        /// <summary>null — можно купить; иначе — почему нельзя (для подписи на кнопке).</summary>
        public static string Block(PlayerProgress p, ShopEntry e)
        {
            if (p.Owns(e.Transport)) return "уже твой";
            if (p.Level < e.MinLevel) return $"с ур. {e.MinLevel}";
            if (e.Requires is { } need && !p.Owns(need)) return $"сначала: {Get(need).Name.ToLowerInvariant()}";
            if (!p.CanAfford(e.Price)) return $"не хватает {PlayerProgress.FormatSum(e.Price - p.Money)}";
            return null;
        }

        public static bool TryBuy(PlayerProgress p, OwnedTransport t)
        {
            var e = Get(t);
            if (e == null || Block(p, e) != null) return false;
            if (!p.TrySpend(e.Price)) return false;
            p.Grant(t);
            return true;
        }
    }
}
