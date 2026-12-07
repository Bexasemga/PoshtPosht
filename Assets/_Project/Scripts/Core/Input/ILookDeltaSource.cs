using UnityEngine;

namespace Posht.Core.Input
{
    /// <summary>Источник дельты обзора в пикселях (например, свайп по правой половине экрана).</summary>
    public interface ILookDeltaSource
    {
        /// <summary>Накопленная с прошлого вызова дельта в пикселях; сбрасывается.</summary>
        Vector2 ConsumeDelta();
    }
}
