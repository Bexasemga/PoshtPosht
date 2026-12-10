using UnityEngine;

namespace Posht.Riding
{
    [CreateAssetMenu(menuName = "Posht/Feel/Walk")]
    public sealed class WalkFeel : ScriptableObject
    {
        [Tooltip("Высота глаз, м"), Range(1.3f, 1.9f)] public float eyeHeight = 1.62f;
        [Tooltip("Покачивание при ходьбе, м"), Range(0f, 0.08f)] public float bobHeight = 0.025f;
        [Tooltip("Частота шагов на бегу, Гц"), Range(0.8f, 3f)] public float stepRate = 1.9f;
        [Tooltip("Дальность «взять», м"), Range(1f, 4f)] public float reach = 2.2f;
        [Tooltip("Руки: вперёд, м"), Range(0.2f, 0.8f)] public float handsForward = 0.42f;
        [Tooltip("Руки: вниз, м"), Range(0f, 0.6f)] public float handsDown = 0.3f;
    }
}
