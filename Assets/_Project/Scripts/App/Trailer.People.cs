using System;
using System.Collections.Generic;
using Posht.Gameplay.NPC;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Трейлер под куполом: чистота кадра. В зале ходят и стоят люди трёх разных систем — толпа <see cref="NpcDirector"/>,
    /// покупатели и грузчики зала (<see cref="PorterWalker"/>: в план голубей 22.12 входила Shopper_Hall_4, её маршрут начинается
    /// в метре от камеры) и сценки <see cref="AmbientLife"/>. DespawnNear видит только первую, поэтому здесь — все разом:
    /// каждый кадр плана прячутся рендеры тех, кто вошёл в конус камеры или подошёл вплотную; после плана всё возвращается.
    /// Рендеры, а не объекты: AmbientLife через полсекунды включил бы группу обратно, а NPC потерял бы место у прилавка.
    /// </summary>
    public sealed partial class Trailer
    {
        sealed class ClearRule
        {
            /// <summary>Ближе к камере (м, по полу) не бывает никого.</summary>
            public float Near = 4f;
            /// <summary>Ходячие (толпа, покупатели и грузчики зала) в конусе камеры ближе этого — спрятать.</summary>
            public float Walkers = 16f;
            /// <summary>То же для стоящих (торг, компании, продавцы); 0 — не трогать: они и есть жизнь фона.</summary>
            public float Still;
            /// <summary>Запас конуса по углу, °: человек исчезает ещё за краем кадра.</summary>
            public float Margin = 14f;
            /// <summary>Круг на полу, где нет никого (место дождя).</summary>
            public Vector3 Spot;
            public float SpotR;
            /// <summary>Герой плана — его не прячем.</summary>
            public Func<Transform> Except;
            /// <summary>Путь камеры известен заранее: кого она встретит по дороге, исчезает до записи или пока он за краем кадра.</summary>
            public bool Ahead;
        }

        sealed class Person { public Transform Root; public Animator Anim; public bool Walks; }

        readonly List<Person> _folk = new();
        readonly Dictionary<Transform, List<Renderer>> _hidden = new();
        readonly HashSet<Animator> _hiddenAnims = new();
        int _clearBefore, _clearDuring, _clearSeen, _clearNearFrame;
        float _clearNearest;

        /// <summary>Люди, включённые сейчас. Корень — тело целиком: сумка и ящик ходока — соседи модели, а не её дети.</summary>
        void RefreshFolk()
        {
            _folk.Clear();
            foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
            {
                if (!a.isHuman) continue;
                if (_film) { var top = a.transform.root.name; if (top.StartsWith("Film_") || top.StartsWith("TrailerActor_")) continue; }   // свои артисты расставлены нарочно
                var npc = a.GetComponentInParent<MarketNpc>();
                var walker = npc ? null : a.GetComponentInParent<PorterWalker>();
                var body = npc || walker ? null : a.GetComponentInParent<CapsuleCollider>();
                var root = npc ? npc.transform : walker ? walker.transform : body ? body.transform : a.transform;
                _folk.Add(new Person { Root = root, Anim = a, Walks = npc || walker });
            }
        }

        void ClearBegin()
        {
            _clearBefore = _clearDuring = _clearSeen = 0;
            _clearNearest = 999f; _clearNearFrame = -1;
            RefreshFolk();
            if (_atm && _atm.blobs) _atm.blobs.Skip = t => _hidden.ContainsKey(t);
        }

        /// <summary>Убрать из кадра лишних людей. Вызывать, когда камера кадра уже стоит, а люди сделали шаг (LateUpdate).</summary>
        void ClearPeople(Shot s, int i)
        {
            var rule = s.Clear;
            if ((i & 7) == 0) RefreshFolk();
            var cp = _cam.transform.position;
            var fwd = _cam.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            float half = Mathf.Atan(Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _cam.aspect) * Mathf.Rad2Deg;
            var except = rule.Except?.Invoke();
            // до записи — с запасом: кто за план успел бы дойти до кадра, исчезает заранее, а не на глазах
            bool pre = i < 0;
            float grow = pre ? 8f : 0f, margin = rule.Margin + (pre ? 20f : 0f);
            if (rule.Ahead && (pre ? (i & 15) == 0 : i % 6 == 0)) ClearAhead(s, i, except);
            foreach (var p in _folk)
            {
                if (!p.Root || _hidden.ContainsKey(p.Root)) continue;
                if (except && (p.Root == except || p.Root.IsChildOf(except) || except.IsChildOf(p.Root))) continue;
                var pos = p.Root.position;
                if (Mathf.Abs(pos.y - cp.y) > 3.2f) continue;              // галерея и подвал — другой этаж
                var to = pos - cp; to.y = 0f;
                float d = to.magnitude;
                bool cone = Vector3.Angle(fwd, to) < half + margin;
                var spot = pos - rule.Spot; spot.y = 0f;
                bool hide = d < rule.Near + (pre && p.Walks ? 2f : 0f)
                            || (cone && d < (p.Walks ? rule.Walkers + grow : rule.Still))
                            || (rule.SpotR > 0f && spot.magnitude < rule.SpotR + (pre && p.Walks ? 3f : 0f));
                bool seen = InFrame(pos);
                if (hide)
                {
                    HidePerson(p);
                    if (pre) _clearBefore++;
                    else
                    {
                        _clearDuring++;
                        if (seen) _clearSeen++;
                        _log.AppendLine($"  {s.Name} кадр {i}: убран {p.Root.name}, {d:0.0} м{(seen ? ", БЫЛ В КАДРЕ" : ", за краем")}");
                    }
                }
                else if (!pre && seen && d < _clearNearest) { _clearNearest = d; _clearNearFrame = i; }
            }
        }

        /// <summary>Прогнать путь камеры вперёд и спрятать тех, кто окажется у неё на дороге: до записи — весь план, дальше — полторы секунды.</summary>
        void ClearAhead(Shot s, int i, Transform except)
        {
            var rule = s.Clear; bool pre = i < 0; float t0 = pre ? 0f : i / (float)Fps + 0.1f, t1 = pre ? s.Seconds : Mathf.Min(s.Seconds, t0 + 1.5f);
            var path = new List<Pose>();
            for (float t = t0; t <= t1; t += 0.12f) path.Add(s.Cam(t));
            foreach (var p in _folk)
            {
                if (!p.Root || _hidden.ContainsKey(p.Root)) continue;
                if (except && (p.Root == except || p.Root.IsChildOf(except) || except.IsChildOf(p.Root))) continue;
                var pos = p.Root.position;
                if (!pre && InFrame(pos)) continue;
                foreach (var c in path)
                {
                    if (Mathf.Abs(pos.y - c.P.y) > 3.2f) continue;
                    var to = pos - c.P; to.y = 0f; float d = to.magnitude;
                    if (d > Mathf.Max(rule.Near, p.Walks ? rule.Walkers : rule.Still) + (p.Walks ? 0.6f : 0f)) continue;
                    var f = c.L - c.P; f.y = 0f; if (f.sqrMagnitude < 1e-5f) f = Vector3.forward;
                    float half = Mathf.Atan(Mathf.Tan(c.Fov * 0.5f * Mathf.Deg2Rad) * _cam.aspect) * Mathf.Rad2Deg + rule.Margin;
                    if (d >= rule.Near && Vector3.Angle(f, to) > half) continue;
                    HidePerson(p); if (pre) _clearBefore++; else _clearDuring++;
                    break;
                }
            }
        }

        /// <summary>Попадает ли человек в видимую часть кадра (с учётом полей 2.39:1) — по ногам, поясу и голове.</summary>
        bool InFrame(Vector3 feet)
        {
            const float bar = (1f - 16f / 9f / Aspect) * 0.5f;
            for (int k = 0; k < 3; k++)
            {
                var v = _cam.WorldToViewportPoint(feet + Vector3.up * (0.1f + 0.8f * k));
                if (v.z > 0f && v.x > -0.02f && v.x < 1.02f && v.y > bar && v.y < 1f - bar) return true;
            }
            return false;
        }

        void HidePerson(Person p)
        {
            var list = new List<Renderer>();
            foreach (var r in p.Root.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; list.Add(r); }
            _hidden[p.Root] = list;
            _hiddenAnims.Add(p.Anim);
        }

        /// <summary>Вернуть всех спрятанных и записать в лог, чист ли был план.</summary>
        void ClearEnd(Shot s)
        {
            foreach (var kv in _hidden)
                foreach (var r in kv.Value) if (r) r.enabled = true;
            string nearest = _clearNearFrame < 0 ? "людей в кадре нет" : $"ближайший в кадре — {_clearNearest:0.0} м (кадр {_clearNearFrame})";
            _log.AppendLine($"{s.Name}: спрятано людей до записи {_clearBefore}, во время {_clearDuring} (на глазах {_clearSeen}); {nearest}");
            _hidden.Clear();
            _hiddenAnims.Clear();
            if (_atm && _atm.blobs) _atm.blobs.Skip = null;
        }
    }
}
