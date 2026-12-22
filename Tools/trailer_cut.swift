// Короткая версия трейлера из уже снятых кадров — без пересъёмки: выбранные планы (или их куски), свои переходы.
// Подписи внизу убираются, титры финала сохраняются.
// Звук: если рядом с trailer.wav лежат шины (trailer_music / trailer_fx / trailer_sting.wav, пишет TrailerAudio) —
// музыка идёт непрерывно, одним куском исходника, который кончается вместе с титром; фоны и звуки режутся по планам
// с равномощными стыками; нарастание и удар переставляются под титр. Без шин — по-старому, кусками trailer.wav.
//
// swift Tools/trailer_cut.swift <папка трейлера> <новая папка> план[@от-до][/переход] ...
//   от-до   — секунды от начала тела плана (по умолчанию всё тело); можно залезть в хвост — кадры там тоже сняты;
//   переход — входящий: dissolve (по умолчанию, 12 кадров), cut, dip, flash, whip, zoom, leak; число — длина: /dissolve20.
// В новую папку пишутся edl.json, ссылки на кадры (cNN/f####.jpg → исходные sNN/…) и trailer.wav, затем:
// swift Tools/trailer_edit.swift <новая папка> <out.mp4>
import Foundation

struct Transition: Codable { var type: String; var frames: Int }
struct Shot: Codable {
    var name: String?
    var dir: String?
    var frames: Int
    var body: Int
    var transitionIn: Transition
    var caption: String?
    var title: String?
    var subtitle: String?
    var card: String?
    var cardSmall: String?
}
struct Edl: Codable { var fps: Int; var width: Int; var height: Int; var aspect: Double; var shots: [Shot]; var audio: String?; var preview: Bool? }

let args = CommandLine.arguments
guard args.count >= 4 else { print("usage: trailer_cut <папка трейлера> <новая папка> план[@от-до][/переход] ..."); exit(1) }
let src = URL(fileURLWithPath: args[1]), dst = URL(fileURLWithPath: args[2])
let edl = try JSONDecoder().decode(Edl.self, from: Data(contentsOf: src.appendingPathComponent("edl.json")))
if edl.preview == true { print("это черновой прогон (preview) — кадров не хватит"); exit(1) }
let fps = edl.fps

var starts: [Int] = []
var t0 = 0
for s in edl.shots { starts.append(t0); t0 += s.body }

// ---------------------------------------------------------------- разбор списка
struct Seg { var src: Int; var a: Int; var b: Int; var tr: Transition }
var segs: [Seg] = []
for spec in args[3...] {
    var name = spec, range: String?, tr = Transition(type: "dissolve", frames: 12)
    if let k = name.firstIndex(of: "/") {
        let t = String(name[name.index(after: k)...]); name = String(name[..<k])
        let type = t.prefix { $0.isLetter }, len = Int(t.drop { $0.isLetter }) ?? (type == "cut" ? 0 : 12)
        tr = Transition(type: String(type), frames: type == "cut" ? 0 : len)
    }
    if let k = name.firstIndex(of: "@") { range = String(name[name.index(after: k)...]); name = String(name[..<k]) }
    guard let i = edl.shots.firstIndex(where: { $0.name == name && $0.dir != nil }) else { print("нет плана «\(name)»"); exit(1) }
    var a = 0, b = edl.shots[i].body
    if let r = range {
        let p = r.split(separator: "-").map { Double($0) ?? 0 }
        a = Int((p[0] * Double(fps)).rounded()); if p.count > 1 { b = Int((p[1] * Double(fps)).rounded()) }
    }
    segs.append(Seg(src: i, a: max(0, a), b: b, tr: tr))
}

// ---------------------------------------------------------------- новый EDL: вначале — проявление из чёрного
let fm = FileManager.default
try? fm.removeItem(at: dst)
try fm.createDirectory(at: dst, withIntermediateDirectories: true)
let lead = 14
var shots: [Shot] = [Shot(name: "black", dir: nil, frames: 10 + lead, body: 10, transitionIn: Transition(type: "cut", frames: 0), card: "")]
var srcRanges: [(Int, Int, Int)?] = [nil]   // (план, первый кадр, кадров) — для звука
for (k, g) in segs.enumerated() {
    let s = edl.shots[g.src]
    let tin = k == 0 ? Transition(type: "dissolve", frames: lead) : g.tr
    let next = k + 1 < segs.count ? segs[k + 1].tr.frames : 0
    var body = g.b - g.a
    if g.a + body + next > s.frames { body = s.frames - next - g.a }    // кадров в хвосте не хватает — короче
    precondition(body > tin.frames + next, "план \(s.name ?? "?"): слишком короткий кусок")
    let dir = String(format: "c%02d", k + 1)
    let d = dst.appendingPathComponent(dir)
    try fm.createDirectory(at: d, withIntermediateDirectories: true)
    for j in 0..<(body + next) {
        let from = src.appendingPathComponent(s.dir!).appendingPathComponent(String(format: "f%04d.jpg", g.a + j))
        guard fm.fileExists(atPath: from.path) else { print("нет кадра \(from.path)"); exit(1) }
        try fm.createSymbolicLink(at: d.appendingPathComponent(String(format: "f%04d.jpg", j)), withDestinationURL: from)
    }
    shots.append(Shot(name: s.name, dir: dir, frames: body + next, body: body, transitionIn: tin, caption: nil,
                      title: s.title, subtitle: s.subtitle, card: nil, cardSmall: nil))
    srcRanges.append((g.src, g.a, body + next))
    print(String(format: "%@  %5.2f–%5.2f с  (%.2f с)", s.name ?? "?", Double(g.a) / Double(fps), Double(g.a + body) / Double(fps), Double(body) / Double(fps)))
}

// ---------------------------------------------------------------- звук
struct Wav { var rate: Int; var ch: Int; var data: [Int16] }
func readWav(_ url: URL) -> Wav? {
    guard let d = try? Data(contentsOf: url), d.count > 44 else { return nil }
    func u32(_ o: Int) -> Int { Int(d[o]) | Int(d[o + 1]) << 8 | Int(d[o + 2]) << 16 | Int(d[o + 3]) << 24 }
    func u16(_ o: Int) -> Int { Int(d[o]) | Int(d[o + 1]) << 8 }
    var o = 12, rate = 48000, ch = 2, bits = 16
    while o + 8 <= d.count {
        let id = String(bytes: d[o..<o + 4], encoding: .ascii) ?? "", sz = u32(o + 4)
        if id == "fmt " { ch = u16(o + 10); rate = u32(o + 12); bits = u16(o + 22) }
        if id == "data" {
            guard bits == 16 else { print("звук: нужен PCM 16 бит"); return nil }
            let n = min(sz, d.count - o - 8) / 2
            var a = [Int16](repeating: 0, count: n)
            _ = a.withUnsafeMutableBytes { d.copyBytes(to: $0, from: (o + 8)..<(o + 8 + n * 2)) }
            return Wav(rate: rate, ch: ch, data: a)
        }
        o += 8 + sz + (sz & 1)
    }
    return nil
}
var outStarts: [Int] = []
var tt = 0
for s in shots { outStarts.append(tt); tt += s.body }
let total = outStarts.last! + shots.last!.frames
var audioName: String? = nil

/// Куски исходной дорожки под планами короткой версии, стыки — равномощные перекрёстные.
func cutBySegments(_ w: Wav, into mix: inout [Float]) {
    let spf = w.rate / fps, ch = w.ch
    for k in 1..<shots.count {
        guard let (si, a0, n) = srcRanges[k] else { continue }
        let fin = shots[k].transitionIn.frames * spf, fout = (shots[k].frames - shots[k].body) * spf, len = n * spf
        let from = (starts[si] + a0) * spf, to = outStarts[k] * spf
        for j in 0..<len {
            var g: Float = 1
            if j < fin { g = sinf(Float.pi / 2 * Float(j) / Float(fin)) }
            if j >= len - fout { g = min(g, cosf(Float.pi / 2 * Float(j - (len - fout)) / Float(max(1, fout)))) }
            for c in 0..<ch {
                let si2 = (from + j) * ch + c, di = (to + j) * ch + c
                if si2 < w.data.count && di < mix.count { mix[di] += Float(w.data[si2]) * g }
            }
        }
    }
}

/// Непрерывный кусок: исходник с секунды from ложится на секунду to выхода, длиной len; края — плавно.
func lay(_ w: Wav, from: Double, to: Double, len: Double, fadeIn: Double, fadeOut: Double, into mix: inout [Float]) {
    let r = Double(w.rate), ch = w.ch
    let a = Int((from * r).rounded()), d = Int((to * r).rounded()), n = Int(len * r), fi = max(1, Int(fadeIn * r)), fo = max(1, Int(fadeOut * r))
    for j in 0..<n {
        let g = min(1, Float(j) / Float(fi)) * min(1, Float(n - j) / Float(fo))
        for c in 0..<ch {
            let si = (a + j) * ch + c, di = (d + j) * ch + c
            if si >= 0 && si < w.data.count && di >= 0 && di < mix.count { mix[di] += Float(w.data[si]) * g }
        }
    }
}

if let a = edl.audio, let w = readWav(src.appendingPathComponent(a)) {
    let spf = w.rate / fps, ch = w.ch, outSec = Double(total) / Double(fps)
    var mix = [Float](repeating: 0, count: total * spf * ch)
    let stem = src.appendingPathComponent(a).deletingPathExtension().path
    func bus(_ n: String) -> Wav? { readWav(URL(fileURLWithPath: stem + "_" + n + ".wav")) }
    if let music = bus("music"), let fx = bus("fx") {
        cutBySegments(fx, into: &mix)
        // музыка кончается вместе с исходником (последние ноты доигрывают, плотность дойры — как в финале), начинается с сильной доли:
        // такт музыки TrailerAudio — 8 восьмых при 92 уд/мин, первый с 0.4 с; доля приходится на проявление из чёрного
        let bar = 8 * 60.0 / 92 / 2, first = 0.4, lead = Double(shots[0].body) / Double(fps)
        let last = shots.count - 1
        let titleOut = Double(outStarts[last]) / Double(fps)
        let titleSrc = Double(starts[segs[last - 1].src] + (edl.shots[segs[last - 1].src].title != nil ? 0 : segs[last - 1].a)) / Double(fps)
        let srcSec = Double(starts.last! + edl.shots.last!.frames) / Double(fps)
        var from = srcSec - outSec
        from = first + ((from + lead - first) / bar).rounded(.down) * bar - lead
        if from < 0 { from = 0 }
        lay(music, from: from, to: 0, len: outSec, fadeIn: min(0.3, lead), fadeOut: 0.01, into: &mix)
        // нарастание (3.5 с до титра) и удар на титре
        if let sting = bus("sting") { lay(sting, from: titleSrc - 3.6, to: titleOut - 3.6, len: min(7.6, outSec - titleOut + 3.6), fadeIn: 0.1, fadeOut: 0.6, into: &mix) }
        for i in 0..<mix.count { mix[i] = tanhf(mix[i] / 32000 * 2) * 32000 }   // шины записаны с запасом 6 дБ, до ограничителя
        print(String(format: "звук: музыка непрерывно с %.2f с исходника, фоны — по планам (%d стыков), титр на %.2f с", from, segs.count - 1, titleOut))
    } else {
        cutBySegments(w, into: &mix)
        print("звук: шин нет — куски сведённой дорожки (музыка на стыках перескакивает)")
    }
    // финал — затухание
    let tail = Int(1.8 * Double(w.rate))
    for j in 0..<tail { let g = Float(tail - j) / Float(tail); for c in 0..<ch { let i = (total * spf - tail + j) * ch + c; if i >= 0 && i < mix.count { mix[i] *= g } } }
    var out = Data()
    func p32(_ v: Int) { var x = UInt32(v).littleEndian; out.append(Data(bytes: &x, count: 4)) }
    func p16(_ v: Int) { var x = UInt16(v).littleEndian; out.append(Data(bytes: &x, count: 2)) }
    out.append("RIFF".data(using: .ascii)!); p32(36 + mix.count * 2); out.append("WAVEfmt ".data(using: .ascii)!)
    p32(16); p16(1); p16(ch); p32(w.rate); p32(w.rate * ch * 2); p16(ch * 2); p16(16)
    out.append("data".data(using: .ascii)!); p32(mix.count * 2)
    var pcm = [Int16](repeating: 0, count: mix.count)
    for i in 0..<mix.count { pcm[i] = Int16(max(-32767, min(32767, mix[i].rounded()))) }
    pcm.withUnsafeBytes { out.append(contentsOf: $0) }
    try out.write(to: dst.appendingPathComponent("trailer.wav"))
    audioName = "trailer.wav"
}

let newEdl = Edl(fps: fps, width: edl.width, height: edl.height, aspect: edl.aspect, shots: shots, audio: audioName, preview: false)
let enc = JSONEncoder(); enc.outputFormatting = [.prettyPrinted]
try enc.encode(newEdl).write(to: dst.appendingPathComponent("edl.json"))
print(String(format: "итого %.1f с, планов %d → %@", Double(total) / Double(fps), segs.count, dst.path))
