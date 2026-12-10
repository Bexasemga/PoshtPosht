using System;

namespace Posht.Gameplay.Economy
{
    /// <summary>Эталонный транспорт заказа (GDD 0.2, 2.5): от него зависят срок T и плата за метр.</summary>
    public enum TransportRef { Cart, Donkey, Van }

    /// <summary>Тип заказа — множитель K_type (GDD 2.5).</summary>
    public enum OrderKind { Normal, Fragile, Urgent, Bulk }

    /// <summary>Разбор оплаты для экрана итогов.</summary>
    public readonly struct PayBreakdown
    {
        public readonly int Base;        // 10 000 + p_d·d + 1 500·n
        public readonly float KType, KSpeed, Q;
        public readonly int Penalty, Tip, Total;
        public readonly bool Failed;     // > 1.5·T — заказ провален (K_speed 0.3)

        public PayBreakdown(int @base, float kType, float kSpeed, float q, int penalty, int tip, int total, bool failed)
        {
            Base = @base; KType = kType; KSpeed = kSpeed; Q = q; Penalty = penalty; Tip = tip; Total = total; Failed = failed;
        }
    }

    /// <summary>
    /// Оплата доставки по GDD 2.5:
    /// Pay = round500((10 000 + p_d·d + 1 500·n) · K_type · K_speed · Q) − Penalty + Tip, не ниже 0.
    /// T = 1.2 · (d / v_ref + 1 с · n + 10 с). Чистая логика — без движка.
    /// </summary>
    public static class DeliveryPay
    {
        public const int BaseFee = 10_000;
        public const int PerUnit = 1_500;

        public static float VRef(TransportRef t) => t switch { TransportRef.Donkey => 3f, TransportRef.Van => 12f, _ => 0.9f };
        public static int PricePerMeter(TransportRef t) => t switch { TransportRef.Donkey => 40, TransportRef.Van => 12, _ => 100 };

        public static float KType(OrderKind k) => k switch
        {
            OrderKind.Fragile => 1.3f,
            OrderKind.Urgent => 1.4f,
            OrderKind.Bulk => 1.2f,
            _ => 1f,
        };

        /// <summary>Лимит времени T, с.</summary>
        public static float TimeLimit(float distance, int units, TransportRef t) => 1.2f * (distance / VRef(t) + units + 10f);

        /// <summary>K_speed: ≤0.6T → 1.25; 0.6T…T → 1.25→1.0; T…1.5T → 1.0→0.8; больше 1.5T → 0.3 (провал).</summary>
        public static float KSpeed(float t, float limit)
        {
            if (limit <= 0f) return 1f;
            float x = t / limit;
            if (x <= 0.6f) return 1.25f;
            if (x <= 1f) return Lerp(1.25f, 1f, (x - 0.6f) / 0.4f);
            if (x <= 1.5f) return Lerp(1f, 0.8f, (x - 1f) / 0.5f);
            return 0.3f;
        }

        /// <summary>Q = 0.5 + 0.5 · среднее состояние (0..1).</summary>
        public static float Quality(float avgCondition01) => 0.5f + 0.5f * Clamp01(avgCondition01);

        public static int Round500(float v) => v <= 100_000f
            ? (int)(Math.Round(v / 500f, MidpointRounding.AwayFromZero) * 500)
            : (int)(Math.Round(v / 1000f, MidpointRounding.AwayFromZero) * 1000);

        /// <param name="distance">маршрут, м</param>
        /// <param name="units">мест в заказе</param>
        /// <param name="seconds">сколько ехал</param>
        /// <param name="avgCondition01">среднее состояние доставленного, 0..1</param>
        /// <param name="lostUnits">потеряно/разбито единиц</param>
        /// <param name="wholesalePrice">оптовая цена единицы (для штрафа)</param>
        /// <param name="penaltyShare">c_p: 0.5 первые дни (Саид-ака делит беду), потом 1</param>
        /// <param name="tipShare">чаевые 0..0.15 от Pay</param>
        /// <param name="priceMultiplier">итог торга (1 = как предложили)</param>
        public static PayBreakdown Compute(float distance, int units, TransportRef transport, OrderKind kind, float seconds,
                                           float avgCondition01, int lostUnits, int wholesalePrice, float penaltyShare = 0.5f,
                                           float tipShare = 0f, float priceMultiplier = 1f)
        {
            int @base = (int)Math.Round(BaseFee + PricePerMeter(transport) * distance + PerUnit * units);
            float limit = TimeLimit(distance, units, transport);
            float ks = KSpeed(seconds, limit);
            float kt = KType(kind);
            float q = Quality(avgCondition01);
            int pay = Round500(@base * kt * ks * q * priceMultiplier);
            int penalty = (int)Math.Round(lostUnits * wholesalePrice * penaltyShare);
            int tip = Round500(pay * Clamp(tipShare, 0f, 0.15f));
            int total = Math.Max(0, pay - penalty + tip);
            return new PayBreakdown(@base, kt, ks, q, penalty, tip, total, seconds > 1.5f * limit);
        }

        /// <summary>
        /// Звёзды за доставку: 3 — в срок, без потерь, состояние ≥ 90 %; 2 — не позже 1.25·T и довёз ≥ 70 %;
        /// 1 — довёз хоть что-то не позже 1.5·T; 0 — провал.
        /// </summary>
        public static int Stars(float seconds, float limit, int delivered, int ordered, float avgCondition01)
        {
            if (delivered <= 0 || ordered <= 0 || seconds > 1.5f * limit) return 0;
            float share = delivered / (float)ordered;
            if (seconds <= limit && delivered >= ordered && avgCondition01 >= 0.9f) return 3;
            if (seconds <= 1.25f * limit && share >= 0.7f) return 2;
            return 1;
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
