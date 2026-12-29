using System;
using System.Collections.Generic;
using System.Globalization;
using Posht.Audio;
using Posht.Gameplay.Economy;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Posht.App
{
    /// <summary>
    /// Чем живёт каждое место (переписано 2026-12-29): прилавок мясника рубит и точит нож, у чайханы льётся чай, у платана возятся воробьи, у арыка бежит вода. Источники находятся сами по именам
    /// моделей: поставил в сцену новую «SM_Food_Plov…» — она зазвучала. Какая модель чем звучит — таблица <see cref="Rows"/>, громкости звуков — Posht.Audio.SoundTable.
    /// Продавцы у прилавков выкрикивают свой товар: голос идёт от живого человека, и губы у него двигаются.
    /// </summary>
    public sealed class PlaceSounds : MonoBehaviour
    {
        // имя модели без «SM_» (или @x,z — точка мира) ^высота : звук… | звук… > выкрики
        // «~» — петля; v громкость; g средняя пауза, с; b ударов подряд; t между ними, с; %n+k — каждый n-й предмет;
        // когда (по умолчанию T): T торговля, F кухня 7–21, W день, A всегда, B птицы, M утро, D летний день, E тёплый вечер, N ночь, L горят лампы, S весна, X зима, K дети гуляют
        internal const string Rows = @"
HallCounter_Butcher ^1.1 : cleaver g10 b4 t.62 | knife_sharpen g27 b4 t.42 | scale g19 | bag g21 | fly~ v.7 D > goshtyangigosht yangiqoygoshti suyagiyoqtozagosht
HallCounter_Meat ^1.1 : cleaver v.8 g15 b3 t.7 | knife_chop g9 b7 t.21 | scale g22 | fridge~ A > goshtyangigosht yangiqoygoshti
HallCounter_Poultry ^1.1 : knife_chop g8 b9 t.16 | bag g17 | paper g20 > tovuqjojabedana
HallCounter_Fish ^1.0 : knife_chop v.8 g11 b6 t.24 | water_small~ v.6 | drip g3 | fridge~ A > baliqtirikbaliq
HallCounter_Sausage ^1.1 : knife_chop g10 b8 t.15 | paper g13 | scale g21 | fridge~ A > kaziqartakolbasa
HallCounter_Kebab ^1.0 : sizzle~ | fire_coals~ v.7 | skewer g8 | fan g12 b4 t.3 | sizzle_drop g3 > issiqkabobaka shashlikkeling
HallCounter_Freezer ^.6 : fridge~ A | paper g26 > muzlatilganarzon muzqaymoqmuzqaymoq
HallCounter_MilkFridge ^.8 : fridge~ A | dish_clink g15 > sutyangisogilgan qatiqqaymoq
HallCounter_DairyChest ^.8 : fridge~ A | dish_clink g18 > sovuqyangi
HallCounter_Churns ^1.0 : ladle g9 b2 t.9 | lid g16 | metal_put g20 | tea_pour v1.2 g18 > qatiqsuzmaqaymoq sutyangisogilgan
HallCounter_Cheese ^1.1 : knife_chop v.6 g15 b3 t.4 | paper g11 | scale g17 > pishloqtatibkoring
HallCounter_Eggs ^1.0 : basket v.6 g18 | paper g14 > uytuxumitoza
HallCounter_Island ^1.0 : lid g15 | scoop g9 | bag g12 | scale g17 > kopgapirmaol hammasiborkeling
HallCounter_Tubs ^.9 : lid g13 | scoop g8 b2 t.7 | bag g11 > tuzlamaachchiq
HallCounter_NonRack ^1.1 : bread_crunch g8 | paper g10 | basket g19 > issiqnontandirdan issiqnonnon
GalleryCounter_Spice ^1.0 : scoop g7 b2 t.6 | grain_pour g11 | scale g15 | bag g14 > ziramurchzira
GalleryCounter_DriedFruit ^1.0 : nuts_pour g8 | scoop g10 | scale g15 | bag g13 > mayizturshak asaltozaasal
GalleryCounter_Tea ^1.0 : nuts_pour v.6 g13 | tea_pour g15 | paper g13 > togasalishifo
GalleryCounter_Ceramics ^1.0 : dish_clink g7 | dish_put g12 > arzonarzon
GalleryCounter_Carpet ^.8 : cloth_put g14 | pat g15 b3 t.4 > kelingkeling
GalleryCounter_Hats ^1.0 : cloth v2 g11 > doppidoppi
GalleryCounter_Fabric ^1.0 : cloth_take g10 | cloth_put g12 > adrasatlas
Stall_Fruit ^1.0 : fruit_roll g14 | scale g19 | bag g16 | basket g24 > olmaanor anjirshaftoli uzumshirinuzum
Stall_MelonPile ^.7 : melon_soft g13 | pat g15 b3 t.34 | melon_take g18 > qovunasaldek tarvuzqipqiziltarvuz qovunshirinasaldek
Stall_Vegetable ^1.0 : fruit_roll g15 | scale g18 | bag g15 | sack_put g26 > pomidoryangi bodringsabzikaram yangiuzilgan
Stall_Spice ^1.0 : scoop g9 b2 t.6 | grain_pour g13 | scale g17 > ziramurchzira
Stall_DriedFruit ^1.0 : nuts_pour g10 | scoop g12 | scale g17 > mayizturshak
Stall_Ceramics ^.9 : dish_clink g12 | dish_put g17 > arzonarzon
Stall_Flowers ^.9 : paper g13 | drip g6 | bee~ S > gulolinggul rayhonxushboyrayhon
Stall_Suzani ^1.2 : cloth_take g17 | cloth_put g19 | flags~ v.4 W %3 > adrasatlas
Stall_Textile ^1.1 : cloth_take g15 | cloth_put g17 > adrasatlas arzonarzon
Stall_Adras ^1.1 : cloth_take g16 | cloth_put g18 > adrasatlas
Stall_Hats ^1.1 : cloth v2 g15 > doppidoppi
Stall_Copper ^1.0 : tin_tap g15 b7 t.24 | hammer_ring v.5 g38 | metal_put g24 > arzonarzon
Stall_Bread ^1.0 : bread_crunch g13 | paper g15 | basket g26 > issiqnonnon nonkeling yangiuzilgan
Stall_Jewelry ^1.0 : coins v.7 g19 | dish_clink v.6 g24 > kelingkeling
Stall_Plov ^.9 : ladle g8 b3 t.75 F | boil~ F | fire_wood~ F | lid g19 F | spoon g11 F > oshtayyor
Stall_Knives ^1.0 : knife_sharpen g14 b6 t.36 | metal_put g20 > pichoqchustpichogi
Stall_Samsa ^1.0 : fire_tandir~ v.8 F | paper g13 F | bread_slap g17 b2 t.8 F > somsaissiqsomsa
Stall_Chaikhana ^.9 : tea_pour g11 F | spoon g9 b3 t.3 F | sip g15 F | simmer~ F > kokchoy marhamat
Stall_Sweets ^1.0 : nuts_pour g15 | paper g12 | bee~ D > kelingkeling
SupplierBooth ^1.0 : paper g12 | stamp g19 | notes g17
Food_Shashlik ^.9 : sizzle~ F | fire_coals~ F | knife_chop g12 b11 t.15 F | skewer g8 F | fan g10 b5 t.28 F | sizzle_drop g3 F > shashlikkeling marhamat
Cafe_Shashlik ^.9 : sizzle~ F | fire_coals~ F | knife_chop g14 b9 t.16 F | skewer g9 F | fan g11 b5 t.28 F | sizzle_drop g3 F > shashlikkeling
Food_Plov ^.9 : fire_wood~ F | boil~ F | ladle g7 b3 t.8 F | lid g20 F | dish_put g12 F > oshtayyor marhamat
Kazan_Plov ^.8 : fire_wood~ F | boil~ F | ladle g9 b3 t.8 F
Kazan_Sumalak ^.8 : fire_wood~ A | boil~ A | ladle g5 b4 t1.05 A | tin_tap v.3 g6 b5 t.17 A
Season_WinterPlov ^.8 : fire_wood~ F | boil~ F | ladle g9 b3 t.8 F > oshtayyor
Food_Lagmon ^1.0 : dough g6 b3 t.42 F | knife_chop g11 b8 t.17 F | boil~ F | ladle g12 F > marhamat
Food_Somsa ^1.0 : fire_tandir~ F | dough g8 b3 t.5 F | bread_slap g9 b2 t.8 F | paper g14 F > somsaissiqsomsa
Food_Table ^.8 : dish_clink g7 F | spoon g6 b2 t.5 F | sip g12 F | tea_pour g19 F
Fair_TastingTable ^.9 : spoon g10 b2 t.5 | dish_clink g12 | paper g17
Dastarkhan ^.2 : dish_clink g7 W | spoon g8 b3 t.4 W | sip g12 W | tea_pour g18 W
Wedding_Table ^.9 : dish_clink g5 W | spoon g7 b2 t.5 W | tea_pour g15 W
Season_SummerTable ^.8 : dish_clink g15 F | tea_pour g21 F | sip g18 F | fly~ v.8 D
Table_Chairs ^.8 : dish_clink g15 F | spoon g14 b3 t.35 F
Bakery ^1.1 : dough g5 b4 t.45 F | bread_crunch g12 F | paper g14 F | basket g21 F > issiqnonnon yangiuzilgan
Bakery_Oven ^1.1 : fire_tandir~ F | bread_slap g10 b3 t.85 F
Yard_Tandir ^.9 : fire_tandir~ F | bread_slap g14 b2 t.9 F
Cafe_Tandoor ^.9 : fire_tandir~ F | bread_slap g12 b2 t.9 F | paper g16 F > issiqnontandirdan
Cafe_Chaikhana ^.7 : tea_pour g8 F | sip g9 F | spoon g7 b3 t.3 F | dish_clink g8 F | simmer~ F | bedana g17 M
Cafe_Juice ^1.0 : tea_pour v1.2 g10 F | dish_clink g11 F | knife_chop v.6 g15 b3 t.35 F
Cafe_Kvass ^1.0 : tea_pour v1.3 g9 | coins g14 | dish_clink g13
Season_Kvass ^1.0 : tea_pour v1.3 g9 | coins g14
Season_IceCream ^.9 : fridge~ | bell g16 b3 t.2 | paper g12
Season_MelonHeap ^.5 : pat g10 b3 t.34 | melon_take g14 | melon_soft g13 > qovunasaldek
Season_WatermelonHeap ^.5 : pat g11 b3 t.3 | melon_take g15 > tarvuzqipqiziltarvuz
Season_TulipCart ^.9 : bee~ S | paper g16 > gulolinggul
Tapchan ^.6 : tea_pour g17 F | sip g16 F | spoon g15 b3 t.3 F | dish_clink g15 F
Nardy ^.7 : dice g7 F | checker g3 F
Flea_Radio ^.8 : mus_radio1~ W %3 | radio_talk~ W %3+1 | mus_radio2~ W %3+2 | radio_tune v.5 g40 W
Flea_Samovar ^.7 : simmer~ | tea_pour g21 | metal_put g26 > arzonarzon
Flea_Books ^.6 : paper g6
Flea_Carpet ^.5 : cloth_put g13 | pat g11 b4 t.36 > kelingkeling
Flea_Tools ^.4 : metal_put g7 | tin_tap g17 b2 t.4 > arzonarzon
Craft_Smith ^1.0 : fire_forge~ | tongs g12 | quench g31 | fan g9 b4 t.6
Craft_Potter ^.8 : clay_slap g9 b2 t.5 | pot_tap g14 b2 t.3 | drip g7
Craft_Carver ^.9 : sand g11 b3 t.5 | wood_tap g13 b3 t.3
Craft_Beshik ^.8 : plane g11 b3 t.7 | wood_tap g15 b4 t.28
Potter_Wheel ^.6 : potter_wheel~
Dorvoz_Rig ^6 : rope g6 W | wood_creak g8 W | flags~ v.7 A
Fountain_Big ^.6 : water_fountain~ A
DrinkFountain ^.9 : water_small~ v.8 A
Hauz ^.1 : water_lap~ A | frog g5 E | water_fountain~ v.9 A
Aryq_4m ^0 : water_aryq~ A %3 | frog g24 E %7
AC_Unit ^.3 : ac~ D
Sign_Lamp ^0 : tube~ L %2
Alley_Gate ^1.2 : wood_creak g55 W %6
Fair_CraftTent ^2.2 : awning g19 A
Show_Hat ^.1 : coins g14
StallLamp_Tube ^0 : tube~ L %2 | tube_blink g19 L %9
Garland_Flags_8m ^0 : flags~ A
Laundry_4m ^1.6 : flags~ v.7 A
Umbrella_Market ^2.2 : awning g15 A
WCanopy_Fruit ^2.6 : awning g18 A | crate_put g20 | fruit_roll g18 | scale g24 > olmaanor arzonarzon
WCanopy_Veg ^2.6 : awning g18 A | sack_put g18 | fruit_roll g20 | crate_put g25 > pomidoryangi bodringsabzikaram
WCanopy_Potato ^2.6 : awning g18 A | sack_put g13 | grain_pour g25 > arzonarzon
WCanopy_Dry ^2.6 : awning g18 A | nuts_pour g15 | sack_put g22 > mayizturshak
Wholesale_Dock ^1.2 : crate_put g6 | sack_put g8 | metal_put g17 | crate_take g9
Wholesale_Warehouse ^1.6 : crate_hit v.5 g15 | rope g24
FloorScale ^.2 : metal_put g12 | sack_put g13 | stamp g25
Truck_Cargo ^1.2 : crate_put g17 | sack_put g21
Truck_Small ^1 : truck_idle~ v.5 M %2 | crate_put g26 | reverse_beep g75 b6 t.95 M
Wholesale_DockRamp ^.8 : reverse_beep g46 b8 t.95 M | tarp g55 M
East_RowShop ^1.4 : shutter g65 M | crate_put g40
BikeRack ^.7 : bike_bell g32 W
Pallet_Sacks ^.6 : sack_take g25
Cat_Sleeping ^.2 : purr~ A | cat g70 A
Donkey_Khurjun ^1.1 : munch g7 W | snort g18 W | bell g11 W | fly~ D | bray g150 W
DonkeyCart_Melons ^1.1 : munch g8 W | snort g20 W | bell g13 W | fly~ D | pat g14 b3 t.35 > qovunasaldek qovunshirinasaldek
Yard_Gate ^1.2 : wood_creak v1.3 g38 W
Park_Wheel ^0 : wheel_motor~ A
Park_Cabin ^1 : wheel_creak g21 A
Park_Swan ^.3 : pedal~ W | water_lap~ v.6 A
Park_Quay ^-.4 : water_lap~ A %6 | frog g15 E %9
Park_Balloons ^2 : balloon g6 W
Flora_Chinar ^7 : sparrow g13 b5 t.24 B | leaves~ A | dove g26 M %2 | dove_laugh g30 B %3 | cicada~ D %2 | cricket~ v.8 E %3 | owl g75 N %4
Tree_chinar ^7 : sparrow g13 b5 t.24 B | leaves~ A | dove g30 M %2 | dove_laugh g34 B %3+1 | cicada~ D %2 | owl g90 N %5
Flora_Mulberry ^5 : sparrow g10 b6 t.2 B | myna g25 B %2 | dove_laugh g28 B %2+1 | leaves~ v.8 A %2 | cicada~ v.7 D %3 | cricket~ v.8 E %4
Tree_Mulberry ^5 : sparrow g10 b6 t.2 B | myna g25 B %2 | leaves~ v.8 A %2
Flora_Willow ^4 : sparrow g17 b4 t.26 B | leaves~ v.8 A | cricket~ E %2 | myna g45 B %3
Flora_Poplar ^9 : leaves~ A %2 | sparrow g23 b4 t.25 B | rook g26 b2 t.8 X %3
Tree_poplar ^9 : leaves~ A | sparrow g23 b4 t.25 B | rook g26 b2 t.8 X %3
Flora_Judas ^3 : sparrow g19 b4 t.24 B | bee~ S
Flora_Apricot ^3 : sparrow g17 b5 t.22 B | bee~ v1.2 S
Flora_Pomegranate ^2 : sparrow g26 b3 t.3 B
Tree_Spruce ^5 : sparrow g25 b3 t.3 B | dove g38 M
Tree_Thuja ^3 : sparrow g17 b6 t.17 B
Flora_Cypress ^5 : sparrow g25 b3 t.3 B | dove g44 M %2
Flora_RoseBush ^.6 : bee~ D | cricket~ v.7 E %3
Flowerbed_Roses ^.5 : bee~ D %2 | cricket~ v.7 E %3
Flora_Lavender ^.4 : bee~ D %2
Flora_Tulips ^.4 : bee~ S %3
Flora_Poppies ^.4 : bee~ S %3
Flora_Iris ^.5 : bee~ S %3
Flora_Hollyhock ^1 : bee~ D %2
Flowerbed_Star ^.4 : bee~ D %2 | cricket~ v.7 E %3
Tub_Oleander ^1 : bee~ D %2
Pot_Marigold ^.4 : bee~ D %3
Pot_Geranium ^.5 : bee~ D %5
Planter_Long ^.5 : bee~ D %3 | cricket~ v.6 E %4
Pergola_4m ^2.3 : sparrow g20 b5 t.22 B %2 | bee~ D %2
Pigeon ^.15 : coo_soft v.7 g30 b2 t1.6 B %4
Bush_Lilac ^1 : sparrow g19 b7 t.15 B | bee~ S %3 | cricket~ v.7 E %3
Bush_Boxwood ^.6 : sparrow g28 b6 t.15 B | cricket~ v.7 E %4
Aivan_Grape ^2 : sparrow g14 b5 t.22 B | bedana g16 M | fly~ v.6 D
ChorsuTurret ^8 : coo_soft g10 b2 t1.7 B | wings g42 B
Mosque ^9 : dove g12 M | coo_soft g13 B
Kukeldash ^8 : dove g12 M | coo_soft g12 B
@30,70 ^1.2 : munch g8 W | snort g15 W | bell v.5 g17 W | fly~ D
@19,20 ^22 : coo_soft g12 b2 t1.7 B | wings g47 B
@-20,18 ^23 : coo_soft g12 b2 t1.7 B | wings g53 B
@-17,-21 ^22 : coo_soft g13 b2 t1.7 B | wings g49 B
@22,-16 ^23 : coo_soft g12 b2 t1.7 B
@2,3 ^27 : coo_soft g15 b2 t1.7 B
@0,0 ^44 : swift g6 b2 t.8 D
@-64,62 ^26 : swift g9 b3 t.7 D
@74,12 ^26 : swift g8 b2 t.8 D
@-10,-104 ^30 : swift g9 b2 t.8 D
@-10,-1200 ^30 : swift g8 b2 t.8 D
@-72,72 ^17 : rook g13 b2 t.7 X
@60,92 ^17 : rook g16 b3 t.6 X
@-8,-90 ^18 : rook g17 b2 t.7 X
@-52,113 ^1 : rooster g33 M | bedana g15 M
@-44,107 ^1 : kids~ K
@-16,-1238 ^1 : kids~ K
@22,-1184 ^1 : kids~ v.8 K
@-128,66 ^1 : dog g44 b3 t.45 N
@122,-92 ^1 : dog g58 b4 t.4 N
@40,128 ^1 : dog g70 b2 t.5 N";

        internal sealed class Note { public string Cue; public bool Loop; public float Vol = 1f, Gap = 10f, Beat = 0.3f, Range; public int Burst = 1, Every = 1, Shift; public char When = 'T'; }
        internal sealed class Row { public string Name; public Vector2? At; public float Up; public readonly List<Note> Notes = new(); public string[] Cries = Array.Empty<string>(); public float Range; public int Count; }
        sealed class Spot { public Transform T; public Vector3 At; public Row Row; public int Index; public float[] Next; public SoundLoop[] Loops; public float CryAt; public bool Near; }

        readonly List<Spot> _spots = new(), _near = new(); readonly bool[] _open = new bool[128]; Func<bool> _busy; float _scan, _hours, _cryAt, _flockAt, _dense = 1f, _gust; int _slice, _flaps; Vector3 _flock; bool _rising;

        public static PlaceSounds Current { get; private set; }
        public int Spots => _spots.Count;
        public int NearNow => _near.Count;
        public int Cries { get; private set; }

        internal static List<Row> Parse()
        {
            var list = new List<Row>(); var inv = CultureInfo.InvariantCulture; float F(string s) => float.Parse(s, NumberStyles.Float, inv);
            foreach (var line in Rows.Split('\n'))
            {
                int c = line.IndexOf(" : ", StringComparison.Ordinal); if (c < 0) continue;
                var head = line[..c].Split(' ', StringSplitOptions.RemoveEmptyEntries); var r = new Row { Name = "SM_" + head[0], Up = F(head[1][1..]) };
                if (head[0][0] == '@') { var p = head[0][1..].Split(','); r.At = new Vector2(F(p[0]), F(p[1])); }
                string body = line[(c + 3)..].TrimEnd('\r', ' '); int cry = body.IndexOf('>'); if (cry >= 0) { r.Cries = body[(cry + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries); body = body[..cry]; }
                foreach (var part in body.Split('|'))
                {
                    var w = part.Split(' ', StringSplitOptions.RemoveEmptyEntries); var n = new Note { Loop = w[0].EndsWith("~"), Cue = w[0].TrimEnd('~') };
                    for (int i = 1; i < w.Length; i++)
                    {
                        string v = w[i][1..];
                        switch (w[i][0])
                        {
                            case 'v': n.Vol = F(v); break; case 'g': n.Gap = F(v); break; case 'b': n.Burst = int.Parse(v); break; case 't': n.Beat = F(v); break;
                            case '%': { int plus = v.IndexOf('+'); n.Every = int.Parse(plus < 0 ? v : v[..plus]); if (plus > 0) n.Shift = int.Parse(v[(plus + 1)..]); break; }
                            default: n.When = w[i][0]; break;
                        }
                    }
                    n.Range = (SoundTable.Get(n.Cue)?.Far ?? 20f) * 0.96f; r.Range = Mathf.Max(r.Range, n.Range); r.Notes.Add(n);
                }
                if (r.Cries.Length > 0) r.Range = Mathf.Max(r.Range, 26f); list.Add(r);
            }
            return list;
        }

        /// <summary>busy — открыта карточка разговора: выкрики рядом молчат.</summary>
        public static PlaceSounds Install(Func<bool> busy)
        {
            if (!Sound.On) return null;
            var s = new GameObject("[PlaceSounds]").AddComponent<PlaceSounds>(); Current = s; s._busy = busy; var by = new Dictionary<string, Row>();
            foreach (var r in Parse()) if (r.At is { } p) s.Add(r, null, new Vector3(p.x, r.Up, p.y)); else by[r.Name] = r;
            Row Match(string name)
            {
                while (true) { if (by.TryGetValue(name, out var r)) return r; int cut = name.LastIndexOf('_'); if (cut < 4) return null; name = name[..cut]; }
            }
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name; if (n.Length < 6 || n[0] != 'S' || n[1] != 'M' || n[2] != '_') continue;
                var r = Match(n); if (r == null || t.parent && t.parent.name.StartsWith("SM_") && Match(t.parent.name) == r) continue;                 // LOD внутри самой модели
                s.Add(r, t, t.position);
            }
            PigeonFlock.Flapped += s.OnFlap; return s;
        }

        void Add(Row r, Transform t, Vector3 at)
        {
            if (r.Cries.Length == 0 && r.Notes.TrueForAll(n => n.Every > 1 && r.Count % n.Every != n.Shift)) { r.Count++; return; }       // «каждый n-й»: остальным и место не нужно
            var s = new Spot { T = t, At = t ? at + Vector3.up * r.Up : at, Row = r, Index = r.Count++, Next = new float[r.Notes.Count], Loops = new SoundLoop[r.Notes.Count], CryAt = Random.Range(2f, 14f) };
            for (int i = 0; i < s.Next.Length; i++) s.Next[i] = Time.time + Random.Range(0.5f, 1.2f) * r.Notes[i].Gap * Random.value; _spots.Add(s);
        }

        void OnDestroy() { PigeonFlock.Flapped -= OnFlap; if (Current == this) Current = null; }

        // ------------------------------------------------------------------ время суток, сезон, погода
        void Hours()
        {
            var sc = Soundscape.Current; float m = sc ? sc.Minutes : 600f, h = m / 60f, rain = sc ? sc.Rain : 0f; var w = Seasons.State.Weights; bool hot = w.y + 0.35f * w.x + 0.2f * w.z > 0.6f, dry = rain < 0.15f; float snow = Seasons.State.Snow;
            _open['T'] = BazaarClock.RowsOpen(m); _open['F'] = h is > 7f and < 21f; _open['W'] = h is > 6f and < 23f; _open['A'] = true; _open['B'] = h is > 5.3f and < 20f && dry; _open['M'] = h is > 5f and < 11f && dry;
            _open['D'] = hot && dry && h is > 9.5f and < 19.7f; _open['E'] = Soundscape.Warm && dry && (h > 20.2f || h < 4f); _open['N'] = h > 21f || h < 5f; _open['L'] = Shader.GetGlobalFloat(NightId) > 0.25f;
            _open['S'] = w.x > 0.5f && dry && h is > 8f and < 18.5f; _open['X'] = (w.w > 0.45f || snow > 0.1f) && h is > 7.5f and < 17.5f; _open['K'] = dry && snow < 0.4f && h is > 9f and < 20.5f; _gust = sc ? sc.Gust : 0.2f; _bare = w.w > 0.6f || snow > 0.2f;
        }
        static readonly int NightId = Shader.PropertyToID("_PoshtNight"); bool _bare; SoundLoop _away; float _awayAt, _flapAt;

        /// <summary>Ветер решает, шумит ли листва и полощут ли флаги.</summary>
        float Wind(string cue) => cue switch { "leaves" => (0.3f + 0.7f * _gust) * (_bare ? 0.2f : 1f), "flags" => 0.12f + 0.88f * _gust, _ => 1f };

        void Update()
        {
            float now = Time.time; Vector3 ear = Sound.EarPos;
            if (now >= _hours) { _hours = now + 1f; Hours(); }
            if (now >= _scan) { _scan = now + 0.6f; Scan(ear); }
            for (int i = _slice; i < _near.Count; i += 4) Live(_near[i], now, ear); _slice = (_slice + 1) & 3;
            if (now >= _cryAt) CryNow(now, ear); if (now >= _flapAt) Flap(now);
            if (_away != null && now > _awayAt) { _away.Stop(1.6f); _away = null; }
            if (_flaps > 0 && now >= _flockAt) { Sound.Play(_flaps >= 4 ? "flock" : "wings", _flock / _flaps, _rising ? 1f : 0.7f, _rising ? 1f : 0.92f); if (_flaps >= 4 && _rising) { _away?.Stop(1f); _away = Sound.Loop("flock_fly", null, _flock / _flaps + Vector3.up * 6f, 1f); _away.Fade = 0.7f; _awayAt = now + 4.2f; } _flaps = 0; }
        }

        /// <summary>Порыв хлопает пологами палаток: чем сильнее ветер, тем чаще и громче.</summary>
        void Flap(float now)
        {
            var sc = Soundscape.Current; float gust = sc ? sc.Gust : 0f, k = Mathf.InverseLerp(0.08f, 0.7f, gust); _flapAt = now + Random.Range(0.5f, 1.5f) * Mathf.Lerp(1.5f, 0.28f, k); if (gust < 0.08f || _near.Count == 0) return;
            var s = _near[Random.Range(0, _near.Count)]; if (!s.Row.Name.StartsWith("SM_Stall_") || s.Row.Name == "SM_Stall_MelonPile") return;      // над горой дынь полога нет
            Sound.Play("awning", s.At + Vector3.up * 1.3f, Mathf.Lerp(0.5f, 1.9f, k) * Random.Range(0.7f, 1f), Random.Range(0.92f, 1.08f));
        }

        void Scan(Vector3 ear)
        {
            _near.Clear();
            foreach (var s in _spots)
            {
                if (s.T) s.At = s.T.position + Vector3.up * s.Row.Up; float r = s.Row.Range, d = (s.At - ear).sqrMagnitude; bool near = d < r * r && (!s.T || s.T.gameObject.activeInHierarchy);
                if (near) _near.Add(s); else if (s.Near) for (int i = 0; i < s.Loops.Length; i++) { s.Loops[i]?.Stop(0.6f); s.Loops[i] = null; }
                s.Near = near;
            }
            _dense = Mathf.Max(1f, _near.Count / 95f);
        }

        void Live(Spot s, float now, Vector3 ear)
        {
            float d = (s.At - ear).magnitude; var notes = s.Row.Notes;
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i]; if (n.Every > 1 && s.Index % n.Every != n.Shift) continue;
                bool on = _open[n.When] && d < n.Range;
                if (n.Loop)
                {
                    if (!on) { if (s.Loops[i] != null) { s.Loops[i].Stop(1.2f); s.Loops[i] = null; } continue; }
                    s.Loops[i] ??= Fresh(n, s); s.Loops[i].Volume = n.Vol * Wind(n.Cue); continue;
                }
                if (now < s.Next[i]) continue;
                s.Next[i] = now + n.Gap * Random.Range(0.55f, 1.5f) * _dense; if (!on) continue;
                float vol = n.Vol; if (n.Cue == "awning") { if (_gust < 0.08f) continue; vol *= Mathf.Lerp(0.4f, 1.6f, Mathf.InverseLerp(0.08f, 0.6f, _gust)); }              // слабый ветер полог только шевелит
                float pitch = Random.Range(0.97f, 1.03f); int k = n.Burst > 2 ? Random.Range(n.Burst - n.Burst / 3, n.Burst + 1) : n.Burst; var at = s.At + new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f));
                Sound.Play(n.Cue, at, vol, pitch); for (int b = 1; b < k; b++) Soundscape.Later(b * n.Beat * Random.Range(0.94f, 1.06f), n.Cue, at, vol * Random.Range(0.75f, 1f), pitch);
            }
        }

        static SoundLoop Fresh(Note n, Spot s) { var l = Sound.Loop(n.Cue, s.T, s.T ? Quaternion.Inverse(s.T.rotation) * (Vector3.up * s.Row.Up) : s.At, 0f, 0.96f + 0.08f * Mathf.Repeat(s.Index * 0.37f, 1f)); l.Fade = 1.2f; if (n.Cue.StartsWith("mus_") || n.Cue.StartsWith("radio")) { l.Pitch = 1f; l.Cutoff = 5200f; } return l; }

        // ------------------------------------------------------------------ выкрики
        void CryNow(float now, Vector3 ear)
        {
            var sc = Soundscape.Current; float trade = sc ? sc.Trade : 1f; _cryAt = now + Random.Range(1.2f, 3.6f) / Mathf.Lerp(0.35f, 1f, trade); if (!_open['T'] || _busy != null && _busy()) return;
            Spot best = null; int seen = 0;
            foreach (var s in _near) if (s.Row.Cries.Length > 0 && now >= s.CryAt && (s.At - ear).sqrMagnitude < 27f * 27f && Random.Range(0, ++seen) == 0) best = s;
            if (best == null) return;
            FaceAnimator who = null; float d = 2.9f * 2.9f;
            foreach (var f in FaceAnimator.All)
            {
                if (!f || !f.isActiveAndEnabled || f.IsSpeaking) continue; var p = f.transform.position - best.At; p.y = 0f; float k = p.sqrMagnitude; if (k >= d || f.GetComponentInParent<MarketNpc>() || f.CompareTag("Player")) continue; d = k; who = f;
            }
            best.CryAt = now + (who ? Random.Range(16f, 34f) : 4f); if (!who) { _cryAt = now + 0.25f; return; }
            if (PeopleSound.Cry(who, best.Row.Cries[Random.Range(0, best.Row.Cries.Length)])) Cries++;
        }

        // ------------------------------------------------------------------ голуби
        void OnFlap(Vector3 at, bool up) { if (_flaps == 0) { _flockAt = Time.time + 0.28f; _flock = Vector3.zero; _rising = up; } _flock += at; _flaps++; }
    }
}
