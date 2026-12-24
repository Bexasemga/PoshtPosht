using System;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Гардероб: чья одежда где лежит (Resources/Wear/SeasonWearSet). Собирает его WearAssets в редакторе.</summary>
    public sealed class SeasonWearSet : ScriptableObject
    {
        [Serializable]
        public struct Item
        {
            public string who;
            /// <summary>Кости по порядку bindposes: одежда садится на те же кости человека по именам.</summary>
            public string[] winterBones, winterFarBones, summerBones;
            public Mesh winter, winterFar, summer;
            public Material[] winterMats, winterFarMats, summerMats;
        }
        public Item[] items;
        public GameObject umbrellaSun, umbrellaRain;
    }
}
