namespace Posht.Riding
{
    /// <summary>
    /// Станции магнитолы — выдуманные: частота и название на экране, что играет в эфире. Музыка и «новости базара» свои (SoundScripts: music.swift, cues_city.radio_talk).
    /// Сами щелчки, эфир и поворотник играет <see cref="CarCabin"/> через Posht.Audio.
    /// </summary>
    public static class CarSounds
    {
        public sealed class Station
        {
            public readonly string Freq, Name, Cue;
            public Station(string freq, string name, string cue) { Freq = freq; Name = name; Cue = cue; }
        }

        public static readonly Station[] Stations =
        {
            new("101.4", "ДОЙРА FM", "mus_radio1"),
            new("104.2", "БОЗОР ХАБАР", "radio_talk"),
            new("98.6", "ЧОЙХОНА", "mus_tea"),
            new("106.0", "НАВО FM", "mus_radio2"),
        };
    }
}
