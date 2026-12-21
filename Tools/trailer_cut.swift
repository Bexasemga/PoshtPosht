// Короткая версия трейлера из уже снятых кадров — без пересъёмки: выбранные планы (или их куски), свои переходы,
// звук — куски trailer.wav с плавными стыками. Подписи внизу убираются, титры финала сохраняются.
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

// ---------------------------------------------------------------- звук: куски исходного trailer.wav, стыки — равномощные перекрёстные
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
if let a = edl.audio, let w = readWav(src.appendingPathComponent(a)) {
    let spf = w.rate / fps, ch = w.ch
    var mix = [Float](repeating: 0, count: total * spf * ch)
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
    // финал — затухание за 1.2 с
    let tail = Int(1.2 * Double(w.rate))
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
