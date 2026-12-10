using System.Collections.Generic;
using UnityEngine;

namespace Posht.Riding
{
    public enum HandsState { Empty, Holding, Inspecting }

    public struct GrabCandidate
    {
        public Vector3 Center;
        public float Radius;
        public GrabCandidate(Vector3 c, float r) { Center = c; Radius = r; }
    }

    /// <summary>Чистая логика рук от первого лица (покрыта EditMode-тестами): выбор цели, состояния, куда положить.</summary>
    public static class GrabLogic
    {
        /// <summary>Что взять: ближе к центру экрана и ближе к глазам. -1 — нечего.</summary>
        public static int PickTarget(Vector3 eye, Vector3 forward, IReadOnlyList<GrabCandidate> items, float reach, float coneDeg)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                var to = items[i].Center - eye;
                float centerDist = to.magnitude;
                float dist = Mathf.Max(0f, centerDist - items[i].Radius);
                if (dist > reach) continue;
                float ang = Vector3.Angle(forward, to);
                float allowed = coneDeg + Mathf.Atan2(items[i].Radius, Mathf.Max(0.1f, centerDist)) * Mathf.Rad2Deg;
                if (ang > allowed) continue;
                float score = ang / Mathf.Max(1f, coneDeg) + dist / Mathf.Max(0.1f, reach) * 0.5f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>Куда положить: на поверхность под взглядом (если она почти горизонтальна и в пределах руки), иначе к ногам перед собой.</summary>
        public static Vector3 PlacePoint(bool hit, Vector3 hitPoint, Vector3 hitNormal, float halfHeight, Vector3 feetFront)
        {
            if (hit && hitNormal.y > 0.6f) return hitPoint + Vector3.up * (halfHeight + 0.01f);
            return feetFront + Vector3.up * (halfHeight + 0.01f);
        }
    }

    /// <summary>Состояния рук: пусто → держу ⇄ рассматриваю → пусто.</summary>
    public sealed class HandsMachine
    {
        public HandsState State { get; private set; }
        public int HeldId { get; private set; } = -1;

        public bool Grab(int id)
        {
            if (State != HandsState.Empty || id < 0) return false;
            HeldId = id;
            State = HandsState.Holding;
            return true;
        }

        public bool ToggleInspect()
        {
            if (State == HandsState.Holding) { State = HandsState.Inspecting; return true; }
            if (State == HandsState.Inspecting) { State = HandsState.Holding; return true; }
            return false;
        }

        public bool Release()
        {
            if (State == HandsState.Empty) return false;
            State = HandsState.Empty;
            HeldId = -1;
            return true;
        }

        public string GrabLabel => State == HandsState.Empty ? "ВЗЯТЬ" : "ПОЛОЖИТЬ";
        public string InspectLabel => State == HandsState.Inspecting ? "ГОТОВО" : "ОСМОТР";
    }
}
