using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>Точка атмосферной частицы на базаре (ставит генератор): пар казана, дым мангала, дым тандыра, пар чайника, струя фонтана.</summary>
    public sealed class AtmosEmitter : MonoBehaviour
    {
        public enum Kind { Steam, Smoke, Tandoor, Tea, Fountain }
        public Kind kind;
        [Tooltip("Ширина источника, м")]
        public float width = 0.5f;
    }
}
