namespace Posht.Gameplay.Player
{
    /// <summary>Что сделает контекстная ГЛАВНАЯ кнопка пешком.</summary>
    public enum FootAction { None, Release, Place, Mount, MountBlocked, Harness, Take }

    /// <summary>
    /// Выбор действия контекстной ГЛАВНОЙ пешком (одна кнопка вместо «Действие» + «Тачка» + «Сесть»).
    /// Приоритет: то, что уже в руках (тачка, товар) → транспорт рядом → ручки тачки → товар рядом.
    /// Толкаешь тачку мимо ишака — кнопка «ОТПУСТИТЬ», а не «СЕСТЬ»; у ручек тачки — «ТАЧКА», а не «взять дыню с тачки».
    /// </summary>
    public static class FootContextLogic
    {
        public static FootAction Choose(bool harnessed, bool carrying, bool vehicleNear, bool canMount, bool atCartHandles, bool cargoNear)
        {
            if (harnessed) return FootAction.Release;
            if (carrying) return FootAction.Place;
            if (vehicleNear) return canMount ? FootAction.Mount : FootAction.MountBlocked;
            if (atCartHandles) return FootAction.Harness;
            if (cargoNear) return FootAction.Take;
            return FootAction.None;
        }

        /// <param name="mountText">Подпись транспорта («СЕСТЬ», «В МАШИНУ») или причина, почему нельзя.</param>
        public static string Label(FootAction a, string mountText) => a switch
        {
            FootAction.Release => "ОТПУСТИТЬ",
            FootAction.Place => "ПОЛОЖИТЬ",
            FootAction.Mount or FootAction.MountBlocked => mountText ?? "СЕСТЬ",
            FootAction.Harness => "ТАЧКА",
            FootAction.Take => "ВЗЯТЬ",
            _ => "ДЕЙСТВИЕ",
        };
    }
}
