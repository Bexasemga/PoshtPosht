using System;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Что езда спрашивает у мира ради звука: какая под копытом дорога и мокро ли на ней. Базар подставляет свои ответы (App/Soundscape), на полигоне — сухой камень.</summary>
    public static class RideSound
    {
        /// <summary>tile, stone, dirt или snow.</summary>
        public static Func<Vector3, string> Road = _ => "stone";
        public static Func<float> Wet = () => 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { Road = _ => "stone"; Wet = () => 0f; }
    }
}
