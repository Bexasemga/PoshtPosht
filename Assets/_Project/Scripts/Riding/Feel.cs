using Posht.DevTools;
using UnityEngine;

namespace Posht.Riding
{
    /// <summary>Загрузка пресетов из Resources/Feel и регистрация в панели ползунков.</summary>
    public static class Feel
    {
        static DonkeyFeel _donkey; static CarFeel _car; static CameraComfort _comfort; static WalkFeel _walk;

        public static DonkeyFeel Donkey => _donkey ? _donkey : _donkey = TuningStore.Register(Load<DonkeyFeel>("DonkeyFeel"), "Ишак");
        public static CarFeel Car => _car ? _car : _car = TuningStore.Register(Load<CarFeel>("CarFeel"), "Машина");
        public static CameraComfort Comfort => _comfort ? _comfort : _comfort = TuningStore.Register(Load<CameraComfort>("CameraComfort"), "Камера и комфорт");
        public static WalkFeel Walk => _walk ? _walk : _walk = TuningStore.Register(Load<WalkFeel>("WalkFeel"), "Пешком");

        /// <summary>Зарегистрировать все пресеты сразу (чтобы панель показывала все вкладки).</summary>
        public static void RegisterAll() { _ = Donkey; _ = Car; _ = Comfort; _ = Walk; }

        static T Load<T>(string name) where T : ScriptableObject
        {
            var a = Resources.Load<T>("Feel/" + name);
            if (a) return a;
            a = ScriptableObject.CreateInstance<T>();
            a.name = name;
            return a;
        }
    }
}
