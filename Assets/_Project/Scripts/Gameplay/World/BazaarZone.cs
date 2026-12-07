using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>Торговая зона базара (фрукты, нон, посуда, ткани, купол, оптовка). Пригодится для спроса по зонам (M3–M4).</summary>
    public sealed class BazaarZone : MonoBehaviour
    {
        public string zoneId;
        public Vector3 size = new(20, 3, 20);

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.3f);
            Gizmos.DrawCube(transform.position + Vector3.up * size.y * 0.5f, size);
        }
    }
}
