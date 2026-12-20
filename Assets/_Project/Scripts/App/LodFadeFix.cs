using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// LODGroup из FBX приходит с CrossFade и шириной перехода 0 (в сцену это не переопределить — у модельных префабов нет
    /// переопределений). Проходы глубины и нормалей Lit (UsePass) дизерят по такому режиму, и SSAO рисует зернистый шум на прилавках.
    /// Растворение уровней детализации нам не нужно, поэтому при старте сцены ставим None. Один проход по группам, без затрат в кадре.
    /// </summary>
    public static class LodFadeFix
    {
        public static int Apply()
        {
            int n = 0;
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
                if (g.fadeMode != LODFadeMode.None && g.lodCount > 0 && g.GetLODs()[0].fadeTransitionWidth <= 0.0001f)   // свои группы с настоящей шириной перехода не трогаем
                { g.fadeMode = LODFadeMode.None; n++; }
            return n;
        }
    }
}
