// Партии игры. Компилируется не сам по себе, а через music.sh: инструменты приходят из Tools/film_sound.swift.
// Длины праздничных петель точны: по их восьмым танцуют люди (MusicSynth.DoiraStep / RubabStep / WeddingStep).
// >>> начало
import Foundation
let SR = 48000.0
struct Spec { var e8: Double, bars: Double, loop = true, lufs = -20.0, mono = false, tail = 3.0, room = 1.0, dome = 1.0 }
let specs: [String: Spec] = [
    "mus_doira": Spec(e8: 0.21, bars: 8, mono: true, dome: 0.2), "mus_rubab": Spec(e8: 0.24, bars: 12, mono: true, dome: 0.3), "mus_wedding": Spec(e8: 0.17, bars: 12, mono: true, dome: 0.3),
    "mus_dorvoz": Spec(e8: 0.15, bars: 12, mono: true, dome: 0.2), "mus_tea": Spec(e8: 0.26, bars: 16, mono: true, dome: 0.3), "mus_title": Spec(e8: 0.30, bars: 32, tail: 5),
    "mus_radio1": Spec(e8: 0.19, bars: 24), "mus_radio2": Spec(e8: 0.24, bars: 16),
    "karnay_call": Spec(e8: 0.20, bars: 4, loop: false, lufs: -18, mono: true, tail: 1.6, dome: 0.4),
    "st_order_new": Spec(e8: 0.13, bars: 1, loop: false, tail: 1.2), "st_order_done": Spec(e8: 0.13, bars: 2, loop: false, tail: 1.8), "st_order_best": Spec(e8: 0.14, bars: 3, loop: false, tail: 2.2),
    "st_fail": Spec(e8: 0.17, bars: 1.5, loop: false, tail: 1.6), "st_level": Spec(e8: 0.14, bars: 3, loop: false, tail: 2.4), "st_goal": Spec(e8: 0.16, bars: 3, loop: false, tail: 2.8),
    "st_respect": Spec(e8: 0.17, bars: 1.5, loop: false, tail: 2.2), "st_find": Spec(e8: 0.11, bars: 1, loop: false, tail: 2.2), "st_task": Spec(e8: 0.12, bars: 1, loop: false, tail: 1.6),
    "st_season": Spec(e8: 0.22, bars: 2, loop: false, tail: 3), "st_day": Spec(e8: 0.21, bars: 2, loop: false, tail: 2.6), "st_start": Spec(e8: 0.15, bars: 2, loop: false, tail: 2.0),
]
func fail(_ s: String) -> Never { FileHandle.standardError.write((s + "\n").data(using: .utf8)!); exit(1) }
let piece = CommandLine.arguments[1]
if piece == "list" { print(specs.keys.sorted().joined(separator: "\n")); exit(0) }
guard let spec = specs[piece] else { fail("нет пьесы \(piece)") }
let E8 = spec.e8, S16 = E8 / 2, beat = E8 * 3, BAR = beat * 2
let BODY = Int((spec.bars * BAR * SR).rounded()), LEN = BODY + Int(spec.tail * SR)
// <<< начало

// >>> партии
/// Верхняя струна дутара идёт за мелодией: так на нём и играют — бой по двум струнам, мелодия сверху.
func dutarTune(_ ns: [N], _ bars: Int, _ pats: [String], _ v: Double, low: Double = 50) {
    for b in 0..<bars { let T = Double(b) * BAR; dutarBar(T, pats[b % pats.count], v * rnd(0.94, 1.03), low: low) { i in let q = T + Double(i) * S16 + 0.001; return ns.last { $0.t <= q }?.m ?? 57 } }
}
func roll(_ t: Double, _ n: Int, _ v0: Double, _ v1: Double, _ step: Double) { for k in 0..<n { let v = v0 + (v1 - v0) * Double(k) / Double(max(1, n - 1)); doira.add(pick(k % 2 == 0 ? kTak : kTik), t + Double(k) * step + hum(0.002), v, k % 2 == 0 ? 0.12 : 0.2) } }
func gliss(_ t: Double, _ ms: [Double], _ step: Double, _ v: Double) { for (i, m) in ms.enumerated() { changNote(m, t + Double(i) * step, v * (0.7 + 0.3 * Double(i) / Double(ms.count)), 2.4) } }

func festivalDoira() {                           // Навруз: две дойры, кайрак, хлопки
    let a = ["D.ttT.D.T.tt", "D.ttTtD.T.tt", "D.ttT.D.T.tt", "D.tTtTD.TtTt", "D..tT.D.T.t.", "D.ttT.D.TtTt", "DtttT.D.T.tt", "D.TtTtDtTtTT"], b = ["d..t..d..t..", "d..tt.d..t.t"]
    for k in 0..<8 { let T = Double(k) * BAR; doiraBar(T, a[k], 1); doiraBar(T + 0.006, b[k % 2], 0.55); stoneBar(T, k % 4 == 3 ? "XxxXxxXxxXxx" : "X.xX.xX.xX.x", 0.7); clap(T + beat, 0.75); if k % 2 == 1 { clap(T, 0.5) }; if k % 4 == 3 { hey(T + beat, 0.8) } }
}
let tuneRubab = "A4:2 A4 G4 F4 E4 | F4:3 D4:3 | F4:2 F4 G4 F4 E4 | >E4:3 C4:3 | D4:2 E4 F4 G4 A4 | Bb4:2 A4 G4:3 | A4 G4 F4 E4 F4 G4 | >A4:6 | C5:2 C5 Bb4 A4 G4 | A4:2 Bb4 A4:3 | G4 F4 E4 F4 E4 C4 | >D4:6"
func festivalRubab() {                           // площадь днём: рубаб, дутар, мягкая дойра
    let top: [Double] = [57, 57, 57, 55, 57, 55, 57, 57, 60, 57, 55, 57]
    for k in 0..<12 { let T = Double(k) * BAR; doiraBar(T, k % 4 == 3 ? "D.ttTtD.TtTt" : k % 2 == 0 ? "D..tT.D.T..t" : "D.ttT.D.T.t.", 0.62); dutarBar(T, k % 2 == 0 ? "X..xx.X.x.xx" : "X.xxx.X.x.x.", 0.72) { i in i < 9 ? top[k] : top[(k + 1) % 12] } }
    rubabLine(ornament(mel(tuneRubab, 0, v: 0.86), grace: 0.05, every: 3, mordent: 4), drone: 50)
}
let tuneWedding = "A4 A4 A4 >Bb4 A4 G4 | A4:3 A4:3 | G4 G4 G4 >A4 G4 F4 | G4:3 G4:3 | F4 F4 F4 >G4 F4 E4 | F4:2 G4 >A4:3 | G4 F4 E4 F4 E4 C4 | >D4:6 | D5:2 D5 C5 Bb4 A4 | Bb4:2 C5 >D5:3 | C5 Bb4 A4 Bb4 A4 G4 | >A4:6"
func festivalWedding() {                         // свадьба: сурнай, карнаи, нагора, «хей!»
    for k in 0..<12 { let T = Double(k) * BAR; doiraBar(T, k % 4 == 3 ? "D.ttTtDtTtTt" : "D.ttTtD.TtTt", 1); drumBar(T, k % 4 == 3 ? "B..N.NB.OoOO" : "B.nN.nB.nN.n", 0.8); clap(T, 0.6); clap(T + beat, 0.95); if k % 4 == 3 { hey(T + beat, 0.95) } }
    surnayLine(ornament(mel(tuneWedding, 0, up: 12, v: 0.88), grace: 0.05, every: 1.9, mordent: 2.9))
    karnayLine(mel(">D3:9 r:3 | r:12 | >D3:3 >A2:3 r:6 | r:12 | >D3:9 r:3 | r:12", 0, v: 0.85).filter { $0.t < 12 * BAR }, g: 0.9)
}
func dorvoz() {                                  // канатоходцы: частая дойра, нагора, короткий сурнай
    for k in 0..<12 { let T = Double(k) * BAR; doiraBar(T, k % 4 == 3 ? "DtTtTtDtTtTT" : k % 2 == 0 ? "D.tTttD.tTtt" : "D.TtttD.TtTt", 1); drumBar(T, k % 4 == 3 ? "N.nNn.NnNnNN" : "N..n.nN..n.n", 0.9) }
    surnayLine(mel("A4 Bb4 A4 G4 A4:2 | A4 Bb4 A4 G4 F4:2 | G4 A4 G4 F4 G4:2 | G4 A4 G4 F4 E4:2 | r:24 | D5 C5 D5 E5 D5:2 | D5 C5 Bb4 C5 A4:2 | Bb4 A4 G4 A4 G4 E4 | >D4:5 r:1", 0, up: 12, v: 0.8), g: 0.9)
}
let tuneTea = "D4:3 E4:3 | F4:2 E4 D4:3 | G4:3 F4 E4 F4 | >E4:6 | F4:2 G4 A4:3 | Bb4 A4 G4 A4:3 | G4 F4 E4 F4 E4 D4 | >E4:6 | A4:3 A4:2 Bb4 | A4:2 G4 F4:3 | G4:3 G4:2 A4 | G4:2 F4 E4:3 | F4 G4 F4 E4 D4:2 | E4 F4 E4 D4 C4:2 | D4 E4 F4 E4 D4 C4 | >D4:6"
func teahouse() { dutarTune(mel(tuneTea, 0), 16, ["X..x..X.x.x.", "X.x.x.X..x..", "X..xx.X.x.xx", "X.....X..x.."], 0.78) }   // чайхана: один дутар, никуда не спешит
func title() {                                   // меню: тема игры — шёпотом, потом полным голосом, и снова тихо
    func B(_ b: Int) -> Double { Double(b) * BAR }
    let ch = chA + chB + chA + ["Bb", "C", "Dm", "F", "Gm", "C", "A", "Dm"]
    padBars(strings, ch, 0, g: 0.7, att: 0.9, rel: 1.0, bright: { q in 700 + 1500 * pow(sin(Double.pi * q / (32 * BAR)), 2) })
    padBars(choir, Array(ch[8..<16]), B(8), g: 0.8, att: 0.8, rel: 1.0, vowel: true, env: ramp(B(8), B(13), 0.4, 1.0), bright: { _ in 2200 })
    for b in 0..<32 {
        let c = chords[ch[b]]!, T = B(b), low = c.pad[0] < 48 ? c.pad[0] + 12 : c.pad[0]; bassNote(c.bass, T, BAR * 0.96, 0.62, pluck: false)
        if b < 28 { dutarBar(T, b < 8 ? "X..x..x..x.." : b < 24 ? "X..xx.X.x.x." : "X.....x..x..", b < 8 ? 0.46 : b < 24 ? 0.60 : 0.42, low: low) { i in i < 6 ? c.pad[2] : c.pad[1] } }
        if b % 2 == 0 || b >= 8 && b < 24 { changArp(ch[b], T, b < 8 || b >= 24 ? 0.34 : 0.40, step: b >= 16 && b < 24 ? 2 : 4) }
        if b >= 6 && b < 26 { doiraBar(T, b >= 16 && b < 24 ? "D..tT.D.T.t." : "D...T.d.T...", b < 8 || b >= 24 ? 0.34 : 0.55) }
        if b >= 16 && b < 24 { stoneBar(T, "X..x..X..xx.", 0.4) }
    }
    rubabLine(mel(themeA, 0, v: 0.52), trem: false); nayLine(ornament(mel(themeB, B(8), v: 0.66), every: 3, mordent: 4))
    ghijakLine(ornament(mel(themeA, B(16), v: 0.70), every: 3, mordent: 4), g: 0.9); rubabLine(mel(themeA, B(16), v: 0.60), trem: true)
    nayLine(ornament(mel("D5:3 F5:3 | E5:4 r:2 | r:3 A4:3 | C5:2 Bb4 A4:3 | Bb4:3 D5:3 | C5:4 r:2 | A4:2 G4 F4 E4 C#4 | D4:5 r:1", B(24), v: 0.52), every: 3, mordent: 5))
    for (b, v) in [(8, 0.5), (16, 0.6), (24, 0.4)] { drums.add(pick(kBoom), B(b), v); cymbal(air, B(b) - BAR * 1.2, BAR * 1.2, 0.35, hit: false) }
}
func radio(_ a: String, _ ca: [String], _ b: String, _ cb: [String], lead: Int) {   // песня из приёмника: куплет, припев, куплет
    let n = Int(spec.bars) / 8
    for s in 0..<n {
        let hook = s % 2 == 1, tune = hook ? b : a, ch = hook ? cb : ca, t0 = Double(s) * 8 * BAR
        for k in 0..<8 {
            let c = chords[ch[k]]!, T = t0 + Double(k) * BAR; drumBar(T, k % 4 == 3 ? "B..o.OB.oOoO" : "B....oB..o..", 0.8); clap(T + beat, hook ? 0.9 : 0.6); doiraBar(T, k % 4 == 3 ? "D.ttTtD.TtTt" : "D.ttT.D.T.tt", 0.7)
            bassNote(c.bass + (c.bass < 34 ? 12 : 0), T, beat * 0.9, 0.95); bassNote(c.bass + (c.bass < 34 ? 12 : 0), T + beat, beat * 0.45, 0.7); bassNote(c.bass + 7, T + beat * 1.66, beat * 0.3, 0.6)
            for i in 0..<6 where i % 3 != 0 { stab(c.pad[i % 3 + 1], T + Double(i) * E8, 0.7) }; if hook { changArp(ch[k], T, 0.42, step: 2) }
        }
        let m = mel(tune, t0, v: 0.86)
        if lead == 0 { rubabLine(m, drone: nil); if hook { nayLine(ornament(mel(tune, t0, up: 12, v: 0.6))) } } else if hook { nayLine(ornament(m.map { N(t: $0.t, d: $0.d, m: $0.m + 12, v: $0.v) })) } else { ghijakLine(ornament(m, every: 3, mordent: 4)) }
        padBars(strings, ch, t0, g: hook ? 1.0 : 0.6, att: 0.2, bright: { _ in 3000 })
    }
}
func play() {
    switch piece {
    case "mus_doira": festivalDoira(); case "mus_rubab": festivalRubab(); case "mus_wedding": festivalWedding(); case "mus_dorvoz": dorvoz(); case "mus_tea": teahouse(); case "mus_title": title()
    case "mus_radio1": radio("D5:2 D5 C5 Bb4 A4 | >C5:3 G4:3 | Bb4:2 Bb4 A4 G4 F4 | >A4:3 F4:3 | G4:2 A4 Bb4 A4 G4 | A4:2 G4 F4:3 | E4 F4 G4 A4 G4 E4 | >D4:6", ["Dm", "C", "Bb", "F", "Gm", "Dm", "C", "Dm"],
                             "A4 D5 D5 >D5:2 E5 | C5 D5 C5 A4:3 | Bb4 C5 C5 >C5:2 D5 | Bb4 C5 Bb4 G4:3 | A4:2 A4 G4 F4 G4 | A4:2 Bb4 >C5:3 | Bb4 A4 G4 A4 G4 E4 | >D4:6", ["Dm", "F", "C", "Gm", "F", "F", "C", "Dm"], lead: 0)
    case "mus_radio2": radio("F4:2 G4 A4:3 | D5:2 C5 A4:3 | Bb4:2 A4 G4 F4 G4 | >A4:6 | C5:2 C5 D5 C5 Bb4 | A4:2 G4 F4:3 | G4 F4 E4 F4 E4 C4 | >D4:6", ["Dm", "F", "Gm", "Dm", "F", "Dm", "C", "Dm"],
                             "A4:3 D5:3 | C5:2 Bb4 A4:3 | G4:3 C5:3 | Bb4:2 A4 G4:3 | F4:2 G4 A4 Bb4 C5 | D5:2 C5 >A4:3 | Bb4 A4 G4 A4 G4 E4 | >D4:6", ["Dm", "F", "C", "Gm", "F", "Bb", "C", "Dm"], lead: 1)
    case "karnay_call": karnayLine(mel(">D3:4 A2:2 | D3 A2 D3 >F3:3 | >D3:5 r:1 | A2:2 D3 >A3:3", 0, v: 0.95), players: 3); for k in 0..<4 { drumBar(Double(k) * BAR, ["B.....N.n.N.", "B..N.NB.NnNN", "B.....N.n.N.", "BnNnNnBNNNNN"][k], 0.8) }
    case "st_order_new": doiraBar(0, "D..T..D.....", 0.8); rubabLine(mel("A4:2 >D5:4", 0, v: 0.85), trem: false); changNote(74, 0.26, 0.5); changNote(81, 0.27, 0.36)
    case "st_order_done": rubabLine(mel("D4 F4 G4 A4 Bb4 C5 | >D5:6", 0, v: 0.88), trem: false); doiraBar(0, "D.t.T.t.TtTt", 0.8); doiraBar(BAR, "D...........", 1); gliss(BAR, [62, 69, 74, 77, 81], 0.035, 0.62); clap(BAR, 0.5)
    case "st_order_best": rubabLine(mel("D4 F4 G4 A4 Bb4 C5 | >D5:2 C5 >D5:3 | >F5:6", 0, v: 0.9), trem: false); surnayLine(mel("D5:2 C5 >D5:3 | >F5:5", BAR, up: 0, v: 0.8)); doiraBar(0, "D.t.T.t.TtTt", 0.9); doiraBar(BAR, "D.ttT.DtTtTt", 1); doiraBar(2 * BAR, "D...........", 1); drums.add(pick(kBoom), 2 * BAR, 0.8); gliss(2 * BAR, [65, 69, 74, 77, 81, 86], 0.035, 0.62); clap(2 * BAR, 0.8); hey(2 * BAR, 0.8)
    case "st_fail": strum(0, [50, 57], 0.7, 0.5); strum(2 * E8, [50, 56], 0.6, 0.4); strum(4 * E8, [50, 53], 0.6, 0.4); strum(6 * E8, [45, 50], 0.72, 1.4); doira.add(pick(kDum), 6 * E8, 0.55)
    case "st_level": karnayLine(mel(">D3:3 >A3:3 | >D4:7 r:2", 0, v: 0.95), players: 2); roll(BAR * 0.5, 12, 0.25, 0.95, S16 / 2 * 1.0); doiraBar(BAR, "D.....D.T.tt", 1); drums.add(pick(kBoom), 0, 0.7); drums.add(pick(kBoom), BAR, 1); gliss(BAR, [62, 65, 69, 74, 77, 81, 86, 89], 0.045, 0.6); clap(BAR, 1); hey(BAR, 1); cymbal(air, BAR, 2.0, 0.7, hit: true)
    case "st_goal": padBars(strings, ["Bb", "C", "D"], 0, g: 0.9, att: 0.12, rel: 0.9, bright: { _ in 2800 }); nayLine(ornament(mel("F5:2 G5 E5:3 | G5:2 A5 >G5:3 | >A5:6", 0, up: 0, v: 0.7), every: 3)); changArp("Bb", 0, 0.45, step: 2); changArp("C", BAR, 0.5, step: 2); gliss(2 * BAR, [62, 66, 69, 74, 78, 81, 86], 0.05, 0.6); doiraBar(0, "D...T.D.T...", 0.7); doiraBar(BAR, "D..tT.DtTtTt", 0.85); doiraBar(2 * BAR, "D...........", 1); drums.add(pick(kBoom), 2 * BAR, 0.8)
    case "st_respect": nayLine(ornament(mel("A4:2 D5 >E5:5", 0, v: 0.7), every: 3)); changNote(62, 0, 0.45); changNote(69, 3 * E8, 0.45); gliss(4 * E8, [74, 76, 81], 0.07, 0.42)
    case "st_find": gliss(0, [74, 77, 81, 86, 89], 0.075, 0.7); changNote(93, 5 * 0.075 + 0.02, 0.55); stoneBar(0, "X.x.........", 0.8)
    case "st_task": gliss(0, [69, 74, 78], 0.085, 0.7); doira.add(pick(kTak), 0.17, 0.7); stoneBar(0, "x.x.X.......", 0.7)
    case "st_season": nayLine(ornament(mel("A4:2 Bb4 A4:3 | D5:5 r:1", 0, v: 0.7), every: 3, mordent: 4)); changArp("Dm", 0, 0.45, step: 2); gliss(BAR, [62, 69, 74, 77, 81], 0.07, 0.5); padBars(strings, ["Gm", "Dm"], 0, g: 0.7, att: 0.4, rel: 1.2, bright: { _ in 1600 })
    case "st_day": dutarTune(mel("A4:2 G4 F4:3 | E4 F4 E4 D4:3", 0), 2, ["X..x..X..x..", "X.x.x.X....."], 0.8); doira.add(pick(kDum), BAR + beat, 0.5); changNote(62, BAR + beat, 0.4); changNote(69, BAR + beat + 0.05, 0.36)
    case "st_start": doiraBar(0, "D.ttTtD.TtTt", 0.9); doiraBar(BAR, "D...........", 1); rubabLine(mel("A4 G4 F4 E4 F4 G4 | >A4:5", 0, v: 0.85), trem: false); gliss(BAR, [57, 62, 65, 69], 0.03, 0.5); drums.add(pick(kBoom), BAR, 0.6)
    default: fail("нет партии \(piece)")
    }
}
play()
// <<< партии

// >>> сведение
var mixBus = Bus(), roomIn = Bus(), domeIn = Bus()
for s in music { let q = loudness(s.l, s.r); if q < -85 { continue }; let g = db(s.lufs - q); mixBus.add(s.l, s.r, g); if s.room > 0 { roomIn.add(s.l, s.r, g * s.room * spec.room) }; if s.dome > 0 { domeIn.add(s.l, s.r, g * s.dome * spec.dome) } }
do { let a = reverb(roomIn.l, roomIn.r, rt: 0.85, dark: 5200, size: 0.45, pre: 0.006, hp: 160); mixBus.add(a.0, a.1, 1); let b = reverb(domeIn.l, domeIn.r, rt: 3.1, dark: 3600, size: 1, pre: 0.028, hp: 190); mixBus.add(b.0, b.1, 1) }
var L: [Double], R: [Double]
if spec.loop {                                   // хвосты нот и эхо заворачиваются в начало; сжатие считается на двух кругах — шва не слышно
    var a = [Double](repeating: 0, count: BODY), b = a; for i in 0..<LEN { a[i % BODY] += Double(mixBus.l[i]); b[i % BODY] += Double(mixBus.r[i]) }; L = a + a; R = b + b
} else { L = mixBus.l.map(Double.init); R = mixBus.r.map(Double.init) }
if spec.mono { for i in 0..<L.count { let m = (L[i] + R[i]) * 0.5; L[i] = m; R[i] = m } }
func eq(_ x: inout [Double]) { var h = Biquad.hp(30), a = Biquad.peak(300, 0.9, -1.8), b = Biquad.shelf(5200, 3.5, high: true); for i in 0..<x.count { x[i] = b.p(a.p(h.p(x[i]))) } }
eq(&L); eq(&R)
func loud() -> Double { let k = spec.loop ? BODY..<(2 * BODY) : 0..<L.count; let q = loudness(L[k].map { Float($0) }, R[k].map { Float($0) }); return q < -80 ? -20 : q }
for pass in 0..<3 {
    let g = db(spec.lufs - loud()); for i in 0..<L.count { L[i] *= g; R[i] *= g }
    let look = Int(0.003 * SR), rel = 1 - exp(-1 / (0.12 * SR)), at = 1 - exp(-3.2 / Double(look)), c = db(-1.2); var need = [Double](repeating: 1, count: L.count), s = 1.0
    for i in 0..<L.count { need[i] = min(1, c / max(1e-9, max(abs(L[i]), abs(R[i])))) }
    for i in 0..<L.count { var m = 1.0; for j in stride(from: i, to: min(L.count, i + look), by: 4) { m = min(m, need[j]) }; s += (m - s) * (m < s ? at : rel); let k = min(s, need[i]); L[i] *= k; R[i] *= k }; _ = pass
}
let cutL = spec.loop ? Array(L[BODY...]) : L, cutR = spec.loop ? Array(R[BODY...]) : R; var oL = cutL.map { Float($0) }, oR = cutR.map { Float($0) }
if !spec.loop { let f = Int(0.5 * SR); for i in 0..<f { let k = Float(smooth(Double(i) / Double(f))); oL[oL.count - 1 - i] *= k; oR[oR.count - 1 - i] *= k } }
if spec.mono {                                   // моно пишем одним каналом
    var d = Data(); func u32(_ v: UInt32) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }; func u16(_ v: UInt16) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
    let n = UInt32(oL.count * 2); d.append("RIFF".data(using: .ascii)!); u32(36 + n); d.append("WAVEfmt ".data(using: .ascii)!); u32(16); u16(1); u16(1); u32(48000); u32(96000); u16(2); u16(16); d.append("data".data(using: .ascii)!); u32(n)
    oL.map { Int16(clamp(Double($0) * 32767 + rnd(-0.5, 0.5), -32768, 32767)) }.withUnsafeBytes { d.append(contentsOf: $0) }; try! d.write(to: URL(fileURLWithPath: CommandLine.arguments[2]))
} else { writeWav(oL, oR, CommandLine.arguments[2]) }
print(String(format: "%@ %.2f с, %.1f LUFS, пик %.1f дБ", piece.padding(toLength: 14, withPad: " ", startingAt: 0), Double(oL.count) / SR, loudness(oL, oR), 20 * log10(max(1e-6, max(peakOf(oL), peakOf(oR))))))
