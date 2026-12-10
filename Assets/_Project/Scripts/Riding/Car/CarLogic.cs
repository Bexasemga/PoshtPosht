using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Дрифт и мини-турбо — чистая логика (EditMode-тесты). Держишь «дрифт» с рулём на скорости ≥ driftMinSpeed —
    /// занос, копится заряд; руль в сторону заноса копит быстрее. Отпустил — выстрел буста уровня 1–3.
    /// </summary>
    public sealed class DriftCharge
    {
        readonly CarFeel _f;
        public bool Drifting { get; private set; }
        public int Dir { get; private set; }
        public float Charge { get; private set; }
        public float BoostTimer { get; private set; }
        public int BoostLevel { get; private set; }
        public int LastFired { get; private set; }

        public DriftCharge(CarFeel f) => _f = f;

        public int Level => Charge >= _f.boost3Time ? 3 : Charge >= _f.boost2Time ? 2 : Charge >= _f.boost1Time ? 1 : 0;
        public bool Boosting => BoostTimer > 0f;
        /// <summary>Прибавка к максимальной скорости в бусте: +5/+6/+7 м/с при boostSpeed = 5.</summary>
        public float BoostExtra => Boosting ? _f.boostSpeed + (BoostLevel - 1) : 0f;

        /// <summary>Возвращает уровень выстрелившего буста (0 — ничего).</summary>
        public int Tick(float dt, bool held, float steer, float speed, bool grounded)
        {
            if (BoostTimer > 0f) BoostTimer = Mathf.Max(0f, BoostTimer - dt);
            if (!Drifting)
            {
                if (held && Mathf.Abs(steer) > 0.3f && speed >= _f.driftMinSpeed && grounded)
                {
                    Drifting = true;
                    Dir = steer > 0f ? 1 : -1;
                    Charge = 0f;
                }
                return 0;
            }
            if (held && speed >= _f.driftMinSpeed * 0.6f)
            {
                bool into = Mathf.Abs(steer) > 0.1f && Mathf.Sign(steer) == Dir;
                Charge += dt * (into ? 1f : 0.5f);
                return 0;
            }
            int lvl = held ? 0 : Level; // скорость упала — занос гаснет без буста
            Drifting = false;
            Charge = 0f;
            if (lvl > 0) Fire(lvl);
            return lvl;
        }

        public void Fire(int level)
        {
            BoostLevel = level;
            LastFired = level;
            BoostTimer = level switch { 3 => _f.boost3Duration, 2 => _f.boost2Duration, _ => _f.boost1Duration };
        }
    }

    /// <summary>Ложная коробка: передача по доле скорости, «обороты» внутри передачи, переключение вверх — событие.</summary>
    public sealed class FakeGearbox
    {
        public int Gear { get; private set; } = 1;
        public float Rpm01 { get; private set; }

        /// <summary>true — переключились вверх (пинок камеры и скорости).</summary>
        public bool Tick(float speed, float maxSpeed, int gears)
        {
            gears = Mathf.Max(1, gears);
            float g = Mathf.Clamp01(Mathf.Abs(speed) / Mathf.Max(1f, maxSpeed)) * gears; // 0..gears
            bool up = false;
            if (g >= Gear && Gear < gears) { Gear++; up = true; }
            else if (Gear > 1 && g < Gear - 1 - 0.12f) Gear--;
            Rpm01 = Mathf.Clamp01(g - (Gear - 1));
            return up;
        }
    }
}
