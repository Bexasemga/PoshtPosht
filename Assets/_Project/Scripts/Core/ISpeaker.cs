namespace Posht.Core
{
    /// <summary>Тот, кто умеет показать, что говорит (лицо персонажа). Реплику над головой рисует UI и не знает о модуле NPC.</summary>
    public interface ISpeaker
    {
        void Speak(float seconds);
    }
}
