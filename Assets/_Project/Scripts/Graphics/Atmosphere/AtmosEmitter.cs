using UnityEngine;

namespace Posht.Graphics
{
    /// <summary>Точка атмосферной частицы на базаре (ставит генератор): пар казана, дым мангала, дым тандыра, пар чайника, струя фонтана, капель с края чаши, водяная пыль над бассейном.</summary>
    public sealed class AtmosEmitter : MonoBehaviour
    {
        public enum Kind { Steam, Smoke, Tandoor, Tea, Fountain, Drip, Mist }
        public Kind kind;
        [Tooltip("Ширина источника, м")]
        public float width = 0.5f;
    }
}
