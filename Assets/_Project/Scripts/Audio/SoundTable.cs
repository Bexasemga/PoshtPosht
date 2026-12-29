using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Posht.Audio
{
    /// <summary>Шина: своя громкость в настройках и свои уступки (пока говорят — музыка тише).</summary>
    public enum Bus { Fx, Voice, Ambience, Music, Ui }

    /// <summary>Как звучит один звук: громкость у источника, разброс, с какого расстояния затихает.</summary>
    public sealed class CueDef
    {
        public string Name; public Bus Bus; public float Gain, PitchJitter, VolJitter, Near, Far, Gap, Wet, Size; public int Max; public bool Loud, Wander;
        internal float Bar; internal int Playing; internal readonly List<float> Ranks = new();

        /// <summary>Громкость на расстоянии d: обратная пропорция (−6 дБ на удвоение), у границы слышимости плавно в ноль.</summary>
        public float At(float d)
        {
            if (d >= Far) return 0f;
            float t = d / Far; t = 1f - t * t; return (d <= Near ? 1f : Near / d) * t * t;
        }
    }

    /// <summary>
    /// Единственное место, где сводится громкость игры. Все файлы испечены одинаково громкими (удар −20 дБ, петля −24 LUFS), поэтому число в таблице — и есть место звука в общей картине.
    /// Столбцы: шина (F эффекты, V голоса, A фон, M музыка, U интерфейс; «!» — не звучит в зоне уважения; «~» — петля не ходит по кругу, а бродит по записи), дБ, разброс высоты, разброс громкости, метров вплотную, метров до тишины,
    /// сколько разом, пауза между одинаковыми (с), доля в эхо, размер источника (м). Звёздочка — любое окончание; точное имя важнее звёздочки, длинное начало важнее короткого.
    /// </summary>
    public static class SoundTable
    {
        const string Rows = @"
F  -15 .06 .20   2   18 14 .03 1   .2 | step_*
F  -13 .06 .20   2   20 10 .03 1   .2 | step_metal step_wood step_gravel step_leaves
F  -11 .08 .20   2   24  8 .05 1   .4 | step_water step_slush
F   -7 .08 .15 2.5   32  4 .08 1    1 | splash_big
F   -9 .05 .12   2   22  3 .10 1   .3 | land stumble bump
F  -22 .08 .30 1.6    9  6 .06 .6  .4 | cloth
F  -16 .08 .20 1.6   11  5 .05 .6  .2 | hand pat
F   -7 .06 .15 2.2   38  6 .04 1   .3 | crate_hit crate_put sack_hit melon_hit
F  -12 .06 .18   2   22  6 .04 1   .3 | crate_take crate_rattle sack_take sack_put melon_soft melon_take cloth_put cloth_take basket fruit_roll tomato
F  -16 .06 .25   2   18  4 .06 1   .4 | crate_rattle
F  -17 .04 .10   2   16  2 0   .8  .3 | melon_roll
F   -4 .07 .12 2.5   42  5 .05 1   .3 | melon_splat dish_break
F  -13 .06 .20   2   20  6 .04 1   .3 | dish_put dish_take metal_put
F  -17 .07 .30 1.8   15  5 .05 1   .3 | dish_clink
F   -6 .02 .05 2.5   38  6 0    1  .6 | cart_*
F  -10 .05 .22 2.5   34  6 .03 1   .5 | cart_joint cart_knock
F  -18 .06 .35   2   18  3 .12 .8  .4 | cart_creak
F   -8 .05 .12 2.2   30  3 .10 1   .4 | cart_down cart_grab
F   -4 .04 .08 2.5   45  2 .20 1   .5 | cart_break cart_tip
F  -12.5 .05 .20   3   48 10 .02 1   .3 | hoof_*
F  -18 .03 .30   3   38  5 .05 1   .2 | bell
F  -10 .06 .20   3   30  2 .50 1   .3 | snort
F!  -1 .05 .08   5  130  2 .80 1   .3 | bray
F  -17 .06 .25   2   14  2 .20 .8  .2 | munch
F   -9 .01 .03   4   95  8 0   .7 1.6 | van_* bus_* truck_* moped
F  -11 .02 .05   4   60  8 0   .7 1.8 | tyre_*
F   -7 .03 .08 3.5   70  3 .10 .8 1.0 | van_start van_stop van_door_open van_door_close air_brake
F  -13 .05 .15   3   30  3 .08 .7 1.0 | van_shift van_thump
F   -5 .05 .10   4   90  3 .12 1   1.0 | van_hit
F  -15 .01 .05 1.2   10  2 0   .4  .3 | blinker
F!  -1 .02 .06   6  190  3 .25 1   .6 | horn_*
F  -12 .05 .15   5   60  3 .60 1   .6 | brake_squeak reverse_beep
F~ -17 .02 .05   4   26  8 0   .8  .6 | fire_*
F~ -13 .02 .05 2.5   26  4 0   .8  .6 | fire_forge
F  -19 .08 .35 1.6   16  4 .05 .8  .4 | fire_pop
F -6.5 .04 .15   3   85  4 .05 1   .3 | hammer_iron
F  -10 .05 .18 2.4   34  4 .06 1   .3 | cleaver
F  -14 .05 .20   2   22  5 .05 1   .3 | knife_chop
F   -9 .04 .18   3   60  4 .05 1   .3 | hammer_ring quench ball_kick bread_slap
F  -13 .05 .20   2   34  6 .04 1   .3 | tongs tin_tap chisel plane wood_tap knife_sharpen dough ladle lid dice checker ball_bounce broom rope shutter
F  -17 .06 .22 1.6   18  6 .05 .9  .3 | sand cradle wood_creak clay_slap pot_tap skewer fan sizzle_drop drip_hiss tea_pour sip spoon nuts_pour grain_pour scoop bag scale paper stamp notes
F   -7 .05 .12 2.5   45  2 .20 1   1  | tarp shutter
F  -13 .05 .15 1.6   16  4 .04 .9  .2 | coins bread_crunch
F~ -14 .02 .05   4   26  5 0   .9  .5 | sizzle sizzle_hard
F~ -17 .02 .05 2.5   18  5 0   .9  .5 | boil simmer
F  -14 .02 .05 1.8   18  5 0   .9  .5 | potter_wheel
A  -15 .06 .25   4   55  7 .06 1   .3 | dove dove_laugh swift coo_soft
A  -18 .06 .30   4   38  6 .08 1   .3 | sparrow
A   -9 .05 .20   5   75  4 .20 1   .3 | myna bedana
A   -8 .04 .20   7  170  3 .30 1   .4 | rook rooster
A  -13 .03 .15   8  170  2 1   1   .4 | owl
A  -12 .06 .20   3   34  8 .03 1   .4 | wings
A   -6 .05 .12   5   75  4 .20 1    4 | flock
A  -12 .04 .08   5   60  3 0   1    4 | flock_fly
A~ -13 .02 .05   5   60  6 0   .8   2 | cicada
A~ -11 .02 .05   5   60  6 0   .8   2 | leaves
A  -18 .02 .06   3   30  6 0   .8  .5 | cricket
A  -24 .06 .15  .8    7  5 0   .5  .1 | fly bee
A  -13 .05 .20   4   50  3 .15 1   .3 | frog
A  -13 .05 .15   2   28  2 .30 1   .2 | cat
A  -24 .02 .05  .9    5  2 0   .5  .3 | purr
A   -9 .05 .18   5  120  3 .20 1   .4 | dog
A~ -16 .02 .05 2.2   20  7 0   .8 1.5 | water_*
A~ -7.5 .02 .05   5   65  4 0   .8   4 | water_fountain
A  -17 .08 .30   2   18  6 .04 1   .2 | drip
A  -14 .05 .20   4   30  5 .10 .8 1.5 | awning gust flags
A~ -13 .00 .00   1   50  2 0   .3   1 | bed_*
A~ -15.5 .00 .00   1   50  2 0   .4   1 | bed_street bed_dome
A~ -15 .00 .00   1   50  2 0   .3   1 | bed_quiet
A~ -17 .00 .00   1   50  2 0   .3   1 | bed_crickets bed_city
A  -23 .02 .05   1    8  5 0   .7  .5 | fridge
A  -20 .02 .05 1.5   14  5 0   .7  .5 | ac
A  -30 .01 .05  .8    5  4 0   .5  .4 | tube
A  -23 .05 .20   1   10  3 .10 .8  .2 | tube_blink
F  -14 .06 .20 2.5   38  2 .20 1   .3 | spark
F  -9.5 .00 .02   8  140  8 0   1    8 | metro_*
F  -10 .02 .05   4   55  4 .08 1    1 | metro_door_open metro_door_close metro_brake turnstile
A  -12 .00 .00   1   50  2 0   .6   1 | metro_hall
V   -7 .00 .00  12  160  2 0   1.4  6 | metro_doors metro_chorsu metro_anhor metro_next_chorsu metro_next_anhor
A  -15 .04 .15   4   50  5 .20 .8   1 | wheel_motor wheel_creak pedal
F  -13 .05 .15   3   36  3 .10 .8  .3 | balloon bike_bell photo phone
F  -16 .06 .20   3   30  4 .08 .8  .6 | whoosh
F  -15 .04 .15 1.2   10  3 .05 .4  .4 | wiper cabin_click
F   -7 .05 .12  10  220  5 .05 1    2 | rocket crackle
F    0 .05 .10  22  420  6 .05 1    6 | burst
V~ -17 .03 .10   4   45  9 0   1    3 | walla walla_hall
V~ -18 .03 .10   4   45  4 0   1    3 | kids
V! -11 .03 .10   5   85  3 .20 1    3 | applause cheer
V! -10 .05 .15   4   50  8 .02 1    1 | clap_beat
V! -13 .05 .15   4   50  8 .02 1    1 | gasp whistle
V! -12 .05 .15 2.5   36  4 .20 1   .3 | laugh_*
V  -13 .05 .20 2.5   26  3 .30 1   .3 | cough sigh
V  -12 .05 .15   2   20  2 .15 .8  .2 | effort
V  -20 .05 .20 1.5    8  2 .15 .5  .2 | breath_run
V!  -8 .03 .10 3.2   75  7 .05 1   .3 | v_*
V!  -3.5 .03 .06   4   90  2 .10 1   .3 | v_player_posht
V   -9 .03 .08   2   32  6 .05 .9  .2 | v_salom_* v_rahmat_* v_xop_* v_mayli_* v_yoqyoq_* v_ha_* v_assalomualaykum_* v_yaxshimisiz_* v_narxijoyidaaka_* v_sekinekansan_* v_birinchimenkeldim_* v_yetolmaysanuka_* v_gol_* v_pasber_*
V   -9 .03 .08   2   32  6 .05 .9  .2 | v_qanchaturadi_* v_ozginatushiring_* v_qimmatku_* v_birkilobering_* v_bugungayetar_* v_koringtatibkoring_* v_buyoqqa_* v_hammasiborkeling_*
V  -12 .04 .12 1.8   20  7 .05 .9  .2 | babble_*
M   -7 .00 .00   6   85  3 0   1    2 | mus_*
M   -3 .02 .05   8  180  1 1   1    1 | karnay_call
M  -16 .00 .00   2   16  3 0   .7  .3 | mus_radio1 mus_radio2 mus_tea radio_static radio_tune radio_talk
M  -10 .00 .00   1    9  2 .10 0    1 | st_*
U  -12 .02 .05   1    9  5 .02 0    1 | ui_*
U  -18 .03 .05   1    9  4 .03 0    1 | ui_move ui_slide ui_count";

        static Dictionary<string, CueDef> _exact; static List<(string head, CueDef def)> _heads; static readonly Dictionary<string, CueDef> Known = new();

        internal static void Reset() { _exact = null; Known.Clear(); }

        static void Parse()
        {
            _exact = new(); _heads = new(); var inv = CultureInfo.InvariantCulture; Known.Clear();
            foreach (var raw in Rows.Split('\n'))
            {
                int bar = raw.IndexOf('|'); if (bar < 0) continue;
                var c = raw[..bar].Split(' ', System.StringSplitOptions.RemoveEmptyEntries); float F(int i) => float.Parse(c[i], NumberStyles.Float, inv);
                foreach (var name in raw[(bar + 1)..].Split(new[] { ' ', '\r' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    var d = new CueDef { Name = name, Bus = c[0][0] switch { 'V' => Bus.Voice, 'A' => Bus.Ambience, 'M' => Bus.Music, 'U' => Bus.Ui, _ => Bus.Fx }, Loud = c[0].Contains("!"), Wander = c[0].Contains("~"), Gain = Mathf.Pow(10f, F(1) / 20f), PitchJitter = F(2), VolJitter = F(3), Near = F(4), Far = F(5), Max = (int)F(6), Gap = F(7), Wet = F(8), Size = F(9) };
                    if (name.EndsWith("*")) _heads.Add((name[..^1], d)); else _exact[name] = d;
                }
            }
            _heads.Sort((a, b) => b.head.Length - a.head.Length);
        }

        /// <summary>Строка таблицы для звука или null, если его забыли описать.</summary>
        /// <summary>Лёгкие звуки интерфейса, от самого лёгкого. Если два пришли в один миг, звучит тот, что правее; все остальные важнее этих.</summary>
        static readonly string[] Light = { "ui_move", "ui_slide", "ui_count", "ui_click", "ui_hint", "ui_close", "ui_open" };
        public static int Weight(string cue) { int i = System.Array.IndexOf(Light, cue); return i < 0 ? Light.Length : i; }

        public static CueDef Get(string cue)
        {
            if (Known.TryGetValue(cue, out var k)) return k;
            if (_exact == null) Parse();
            if (!_exact.TryGetValue(cue, out var d)) foreach (var (head, def) in _heads) if (cue.StartsWith(head, System.StringComparison.Ordinal)) { d = def; break; }
            return Known[cue] = d;
        }
    }
}
