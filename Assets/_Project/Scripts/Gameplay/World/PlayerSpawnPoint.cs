using UnityEngine;

namespace Posht.Gameplay.World
{
    /// <summary>Точка появления игрока (выход из метро «Чорсу»).</summary>
    public sealed class PlayerSpawnPoint : MonoBehaviour
    {
        void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.5f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.9f, transform.forward * 2f);
        }
    }
}
