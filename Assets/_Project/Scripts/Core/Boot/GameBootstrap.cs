using Posht.Core.Events;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Posht.Core.Boot
{
    /// <summary>
    /// Composition root уровня игры. Живёт в Boot-сцене (DontDestroyOnLoad): создаёт глобальные сервисы
    /// и загружает игровую сцену. Сервисы добавляются здесь по мере этапов (ITimeProvider, EconomyService, ISaveBackend…).
    /// Доступ к Current — ТОЛЬКО из SceneInstaller'ов; остальные объекты получают зависимости через Init(...).
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string firstScene = SceneNames.Chorsu;

        public static GameBootstrap Current { get; private set; }
        public EventBus Events { get; private set; }

        /// <summary>Если сцену запустили напрямую (без Boot) — создаёт bootstrap на лету.</summary>
        public static GameBootstrap EnsureExists()
        {
            if (Current != null) return Current;
            var go = new GameObject("[Bootstrap]");
            var boot = go.AddComponent<GameBootstrap>();
            boot.firstScene = SceneManager.GetActiveScene().name;
            return boot;
        }

        void Awake()
        {
            if (Current != null && Current != this) { Destroy(gameObject); return; }
            Current = this;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            Events = new EventBus();
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            if (!SceneManager.GetSceneByName(firstScene).isLoaded)
                SceneManager.LoadScene(firstScene, LoadSceneMode.Single);
        }
    }
}
