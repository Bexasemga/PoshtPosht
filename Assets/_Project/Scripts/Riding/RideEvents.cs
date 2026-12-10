using System;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>События езды для мира: «Иа!»/гудок — люди вокруг расступаются.</summary>
    public static class RideEvents
    {
        /// <summary>Позиция, радиус, кто сигналит (Transform транспорта).</summary>
        public static event Action<Vector3, float, Transform> Honk;
        public static void RaiseHonk(Vector3 pos, float radius, Transform source) => Honk?.Invoke(pos, radius, source);
    }
}
