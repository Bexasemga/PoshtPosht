namespace Posht.App
{
    /// <summary>
    /// Числа столбиков у рядов (Ф7.1) — общие для генератора сцены и smoke-проверки «микровэн упирается в столбики».
    /// Ряды тканей в болванке: центр (-75, -5), 50×50 м; линия столбиков — на <see cref="Inset"/> внутрь от края тротуара.
    /// </summary>
    public static class ChorsuBollardsInfo
    {
        public const float Pitch = 1.6f;
        public const float Inset = 0.4f;
        public const float TextilesCenterX = -75f;
        public const float TextilesNorthLineZ = -5f + 25f - Inset;
    }
}
