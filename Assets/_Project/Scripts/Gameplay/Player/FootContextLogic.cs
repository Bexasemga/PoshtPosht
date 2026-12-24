namespace Posht.Gameplay.Player
{
    /// <summary>Что сделает контекстная ГЛАВНАЯ кнопка пешком.</summary>
    public enum FootAction { None, Release, Place, Mount, MountBlocked, Harness, Take, Use }

    /// <summary>
    /// Выбор действия контекстной ГЛАВНОЙ пешком (одна кнопка вместо «Действие» + «Тачка» + «Сесть»).
    /// Приоритет: то, что уже в руках (тачка, товар) → транспорт рядом → упавший товар рядом → ручки тачки.
    /// Толкаешь тачку мимо ишака — кнопка «ОТПУСТИТЬ», а не «СЕСТЬ». Дыня упала у ручек — сначала «ВЗЯТЬ» (плейтест 15.12:
    /// F хватал тачку вместо дыни). cargoNear — только товар на земле: с тачки кнопка его не снимает.
    /// </summary>
    public static class FootContextLogic
    {
        public static FootAction Choose(bool harnessed, bool carrying, bool vehicleNear, bool canMount, bool atCartHandles, bool cargoNear)
        {
            if (harnessed) return FootAction.Release;
            if (carrying) return FootAction.Place;
            if (vehicleNear) return canMount ? FootAction.Mount : FootAction.MountBlocked;
            if (cargoNear) return FootAction.Take;
            if (atCartHandles) return FootAction.Harness;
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
