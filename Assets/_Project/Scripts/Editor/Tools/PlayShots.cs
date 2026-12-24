using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Снимки идущей игры прямо из редактора, без сборки .app: открывает Chorsu и входит в игру; дальше работает App/HallShots.
    /// Запуск БЕЗ -quit: Unity -batchmode -projectPath . -executeMethod Posht.EditorTools.Tools.PlayShots.Run -hallshots папка вид,вид -mute.
    /// Нужен, когда менялись шейдеры или сцена: старая сборка их не увидит. Редактор закрывает сама съёмка.
    /// </summary>
    public static class PlayShots
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chorsu.unity");
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;      // иначе первые кадры голубые: шейдер ещё собирается
            Debug.Log("[PlayShots] вход в игру");
            EditorApplication.EnterPlaymode();
        }
    }
}
