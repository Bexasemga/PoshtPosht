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
            Debug.Log($"[PlayShots] вход в игру; звук редактора был заглушён: {EditorUtility.audioMasterMute}");
            EditorUtility.audioMasterMute = false;                     // звук пишем и слушаем; тишину просят ключом -mute
            if (!Application.isBatchMode)      // снимки с интерфейсом (-v4shots, -smoketest) берутся из окна игры: оно должно быть открыто
            {
                var game = (EditorWindow)ScriptableObject.CreateInstance(System.Type.GetType("UnityEditor.GameView,UnityEditor"));
                game.ShowUtility(); game.minSize = new Vector2(1280f, 741f); game.position = new Rect(20f, 60f, 1280f, 741f);   // 16:9 + полоса вкладки
                game.Focus();
            }
            EditorApplication.EnterPlaymode();
        }
    }
}
