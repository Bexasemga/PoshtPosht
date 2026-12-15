using System.Collections.Generic;
using Posht.Gameplay.Items;
using UnityEngine;

namespace Posht.Gameplay.Cart
{
    /// <summary>
    /// Объём над платформой тачки: какие товары сейчас «на тачке». Проверяется геометрией (OBB),
    /// а не триггерами — надёжно при любых скоростях и без лишних физ-событий.
    /// </summary>
    public sealed class CartCargoZone : MonoBehaviour
    {
        public Vector3 centerLocal = new(0f, 0.75f, 0f);
        public Vector3 sizeLocal = new(0.9f, 0.6f, 1.4f);
        [Tooltip("Слоты для погрузки руками (локально, над платформой). Первые 6 — нижний ряд 2×3, " +
                 "ещё 3 — верхний ряд «горкой» в ложбине между нижними (как на референсе). Бриф: 6–10 дынь.")]
        public Vector3[] slots =
        {
            new(-0.2f, 0.7f, 0.4f), new(0.2f, 0.7f, 0.4f),
            new(-0.2f, 0.7f, 0f), new(0.2f, 0.7f, 0f),
            new(-0.2f, 0.7f, -0.4f), new(0.2f, 0.7f, -0.4f),
            new(0f, 0.84f, 0.4f), new(0f, 0.84f, 0f), new(0f, 0.84f, -0.4f),
        };

        public int Capacity => slots.Length;

        [Header("Удержание груза (15.12)")]
        [Tooltip("Груз держится в своих слотах, пока тачка ускоряется вбок/вдоль не сильнее этого, м/с². Резкий поворот, " +
                 "удар или рывок требуют больше — груз отстаёт, качается (предупреждение) и, отстав на releaseLag, падает честно.")]
        public float holdAccel = 7f;
        [Tooltip("Жёсткость удержания: собственная частота пружины слота, рад/с")]
        public float holdFrequency = 9f;
        [Tooltip("Отстал от слота дальше этого (м, в плоскости кузова) — отпускаем")]
        public float releaseLag = 0.2f;
        [Tooltip("С какой доли предела груз начинает заметно качаться (предупреждение)")]
        [Range(0.3f, 1f)] public float wobbleFrom = 0.6f;

        /// <summary>0..1+: насколько груз близок к тому, чтобы съехать (≥ 1 — уже съезжает). Для подсказки и вибрации.</summary>
        public float Wobble { get; private set; }
        /// <summary>Сколько товаров сорвалось со слотов за всё время (для подсказки «уронил»).</summary>
        public int Released { get; private set; }

        readonly Dictionary<CargoItem, int> _slotOf = new();
        readonly HashSet<CargoItem> _loose = new();
        Rigidbody _body;

        readonly List<CargoItem> _tracked = new();

        /// <summary>Товары, за которыми следим (все, что когда-либо грузили/положили на эту тачку).</summary>
        public void Track(CargoItem item)
        {
            if (item && !_tracked.Contains(item)) _tracked.Add(item);
        }

        public bool Contains(Vector3 world)
        {
            var p = transform.InverseTransformPoint(world) - centerLocal;
            var h = sizeLocal * 0.5f;
            return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
        }

        public int Count(out float mass, out int damaged)
        {
            int n = 0; mass = 0f; damaged = 0;
            foreach (var it in _tracked)
            {
                if (!it || !it.gameObject.activeInHierarchy || it.IsCarried || !Contains(it.transform.position)) continue;
                n++;
                mass += it.Mass;
                if (it.Damage > 0f) damaged++;
            }
            return n;
        }

        public int Count() => Count(out _, out _);

        /// <summary>Сколько на тачке и среднее состояние (1 − повреждение) лежащего товара, 0..1.</summary>
        public int CountWithCondition(out float avgCondition)
        {
            int n = 0; float sum = 0f;
            foreach (var it in _tracked)
            {
                if (!it || !it.gameObject.activeInHierarchy || it.IsCarried || !Contains(it.transform.position)) continue;
                n++;
                sum += 1f - it.Damage;
            }
            avgCondition = n > 0 ? sum / n : 0f;
            return n;
        }

        /// <summary>Товары, за которыми следит тачка.</summary>
        public IReadOnlyList<CargoItem> Tracked => _tracked;

        /// <summary>
        /// Удержание: каждый лежащий на тачке товар тянется к своему слоту пружиной в плоскости кузова, сила ограничена
        /// m·holdAccel (как трение с бортиком). Вертикаль не трогаем — кочка подбрасывает груз по-настоящему.
        /// Без удержания 9 дынь (36 кг при тачке 30 кг) после бордюра съезжали на один бок и клали тачку набок.
        /// </summary>
        void FixedUpdate()
        {
            if (!_body) _body = GetComponent<Rigidbody>();
            if (!_body) return;
            var up = transform.up;
            float wob = 0f, w = holdFrequency;
            foreach (var it in _tracked)
            {
                if (!it || !it.gameObject.activeInHierarchy || it.IsCarried || it.Body.isKinematic || !Contains(it.transform.position))
                {
                    if (it) { _slotOf.Remove(it); _loose.Remove(it); }
                    continue;
                }
                var rb = it.Body;
                var vrel = rb.linearVelocity - _body.GetPointVelocity(rb.position);
                if (_loose.Contains(it))
                {
                    // сорвавшийся товар, если остался в кузове, снова держим, когда он улёгся
                    if (vrel.magnitude > 0.25f) continue;
                    _loose.Remove(it);
                }
                if (!_slotOf.TryGetValue(it, out int slot))
                {
                    slot = NearestFreeSlot(rb.position);
                    if (slot < 0) continue;
                    _slotOf[it] = slot;
                }
                var d = transform.TransformPoint(slots[slot]) - rb.position;
                d -= up * Vector3.Dot(d, up);
                if (d.magnitude > releaseLag) { _slotOf.Remove(it); _loose.Add(it); Released++; continue; }
                vrel -= up * Vector3.Dot(vrel, up);
                float m = rb.mass, cap = m * holdAccel;
                var f = m * (w * w * d - 1.6f * w * vrel);
                float ratio = f.magnitude / cap;
                if (ratio > wob) wob = ratio;
                f = Vector3.ClampMagnitude(f, cap);
                rb.AddForce(f);
                _body.AddForceAtPosition(-f, rb.position); // реакция: груз давит на кузов, импульс не берётся из ниоткуда
                if (ratio > wobbleFrom)
                {
                    // предупреждение: груз заметно раскачивается, прежде чем съехать
                    float k = Mathf.InverseLerp(wobbleFrom, 1f, ratio);
                    rb.AddTorque(transform.forward * (Mathf.Sin(Time.time * 23f + slot) * 3f * k), ForceMode.Acceleration);
                }
            }
            // плавный спад, быстрый рост — подсказка не мигает
            Wobble = wob > Wobble ? wob : Mathf.MoveTowards(Wobble, wob, Time.fixedDeltaTime * 1.5f);
        }

        int NearestFreeSlot(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            int best = -1; float bestD = 0.3f * 0.3f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (_slotOf.ContainsValue(i)) continue;
                float dd = (slots[i] - local).sqrMagnitude;
                if (dd < bestD) { bestD = dd; best = i; }
            }
            return best;
        }

        /// <summary>Сбросить удержание (новый заказ: дыни вернули на места).</summary>
        public void ResetHold() { _slotOf.Clear(); _loose.Clear(); Released = 0; Wobble = 0f; }

        /// <summary>Свободный слот для погрузки (мировая точка) или null.</summary>
        public Vector3? FreeSlot(float clearance = 0.12f)
        {
            foreach (var s in slots)
            {
                var w = transform.TransformPoint(s);
                if (!Physics.CheckSphere(w, clearance, 1 << Core.ProjectLayers.Cargo, QueryTriggerInteraction.Ignore))
                    return w;
            }
            return null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.3f);
            Gizmos.DrawWireCube(centerLocal, sizeLocal);
            foreach (var s in slots) Gizmos.DrawSphere(s, 0.04f);
        }
    }
}
