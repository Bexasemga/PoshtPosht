using Posht.Core.Events;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Posht.Core.Boot
{
    /// <summary>
    /// Composition root. Живёт в Boot-сцене: создаёт сервисы (пока только EventBus)
    /// и загружает игровую сцену. Сервисы будут добавляться здесь по мере этапов
    /// (ITimeProvider, EconomyService, ISaveBackend ...), а не через синглтоны.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string firstScene = SceneNames.Chorsu;

        public EventBus Events { get; private set; }

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;
            Events = new EventBus();
        }

        void Start()
        {
            if (!SceneManager.GetSceneByName(firstScene).isLoaded)
                SceneManager.LoadScene(firstScene, LoadSceneMode.Single);
        }
    }
}
