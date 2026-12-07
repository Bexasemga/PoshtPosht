namespace Posht.Core.Diagnostics
{
    /// <summary>Объект, который хочет показать строку в debug-оверлее (F3).</summary>
    public interface IDebugInfoSource
    {
        string DebugInfo { get; }
    }
}
