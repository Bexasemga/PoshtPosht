using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Длящийся звук: гул мотора, вода, огонь, толпа. Держит его тот, кто звучит, и просто меняет громкость и высоту; голос он занимает, только пока слышен.
    /// Поэтому в мире могут стоять сотни петель — играют самые громкие для уха.
    /// </summary>
    public sealed class SoundLoop
    {
        public string Cue { get; internal set; }
        public Transform Follow; public Vector3 At;
        /// <summary>Громкость 0…1 относительно таблицы; меняется плавно сама.</summary>
        public float Volume = 1f, Pitch = 1f, Cutoff = 22000f;
        /// <summary>Секунд на нарастание и затухание.</summary>
        public float Fade = 0.35f;
        /// <summary>Общий фон без места в мире: стереопара, стоящая вокруг слушателя и поворачивающаяся вместе с миром.</summary>
        public bool Bed;
        /// <summary>Мимо паузы и эха — музыка меню.</summary>
        public bool Dry;

        internal CueDef Def; internal float Now, Heard = -1f, Veil = 1f, Look, Until; internal bool Dead, Attached, Other, Forced; internal SoundVoice V, V2; internal int Pick = -1, Mark = -1, Space; internal float Quiet, MarkAt; internal AudioClip MarkClip;

        public bool Playing => V;
        /// <summary>Насколько слышна сейчас (с учётом расстояния и стен).</summary>
        public float Audible => V ? V.Level : 0f;
        public AudioClip Clip => V ? V.Src.clip : null;
        /// <summary>Где сейчас запись и её длина, с: по ним танцоры попадают в такт.</summary>
        public float Position => V && V.Src.clip ? V.Src.time : 0f;
        public float Length => V && V.Src.clip ? V.Src.clip.length : 0f;
        public void Stop(float fade = 0.35f) { Dead = true; Fade = Mathf.Max(0.02f, fade); }
    }

    /// <summary>Ручка разового звука: можно узнать, звучит ли он ещё, и прервать.</summary>
    public readonly struct Shot
    {
        internal readonly SoundVoice V; internal readonly int Order;
        internal Shot(SoundVoice v) { V = v; Order = v ? v.Order : 0; }
        public bool Playing => V && V.Busy && V.Order == Order;
        public float Length => Playing && V.Src.clip ? V.Src.clip.length / Mathf.Max(0.05f, V.Pitch) : 0f;
        public void Stop(float fade = 0.08f) { if (Playing) V.Leave(fade); }
        public void Volume(float v) { if (Playing) V.Vol = v; }
    }
}
