// Контактный лист превью трейлера: по строке на план (кадры начала, середины и конца), подпись — номер и имя плана.
// swift Tools/trailer_sheet.swift <папка трейлера> <выход.jpg> [ширина кадра, по умолчанию 480] [первый план] [последний план]
// Папка — то, что пишет App/Trailer.cs (-trailer [dome] preview): sNN/f####.jpg + edl.json.
import AppKit
import Foundation

struct Shot: Codable { var name: String?; var dir: String? }
struct Edl: Codable { var shots: [Shot] }

let args = CommandLine.arguments
guard args.count >= 3 else { print("usage: trailer_sheet <folder> <out.jpg> [cellWidth] [from] [to]"); exit(1) }
let root = URL(fileURLWithPath: args[1])
let cellW = args.count > 3 ? (Int(args[3]) ?? 480) : 480
let from = args.count > 4 ? (Int(args[4]) ?? 0) : 0
let to = args.count > 5 ? (Int(args[5]) ?? 999) : 999
let fm = FileManager.default

var names: [String: String] = [:]
if let d = try? Data(contentsOf: root.appendingPathComponent("edl.json")), let edl = try? JSONDecoder().decode(Edl.self, from: d) {
    for s in edl.shots { if let dir = s.dir, let n = s.name { names[dir] = n } }
}

let dirs = ((try? fm.contentsOfDirectory(atPath: root.path)) ?? [])
    .filter { $0.hasPrefix("s") && Int($0.dropFirst()) != nil }
    .filter { let k = Int($0.dropFirst())!; return k >= from && k <= to }
    .sorted()
var rows: [(String, [URL])] = []
for d in dirs {
    let u = root.appendingPathComponent(d)
    let files = ((try? fm.contentsOfDirectory(atPath: u.path)) ?? []).filter { $0.hasSuffix(".jpg") }.sorted()
    if files.isEmpty { continue }
    let pick = files.count <= 3 ? files : [files[0], files[files.count / 2], files[files.count - 1]]
    rows.append(("\(d) \(names[d] ?? names[u.path] ?? "")", pick.map { u.appendingPathComponent($0) }))
}
guard !rows.isEmpty else { print("кадров нет в \(root.path)"); exit(1) }

let cellH = cellW * 9 / 16, label = 26, cols = 3
let W = cols * cellW, H = rows.count * (cellH + label)
guard let ctx = CGContext(data: nil, width: W, height: H, bitsPerComponent: 8, bytesPerRow: 0,
                          space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { exit(1) }
ctx.setFillColor(CGColor(gray: 0.08, alpha: 1)); ctx.fill(CGRect(x: 0, y: 0, width: W, height: H))
NSGraphicsContext.current = NSGraphicsContext(cgContext: ctx, flipped: false)
let font = NSFont.systemFont(ofSize: 17, weight: .semibold)
for (r, row) in rows.enumerated() {
    let top = H - r * (cellH + label)
    NSAttributedString(string: row.0, attributes: [.font: font, .foregroundColor: NSColor.white])
        .draw(at: NSPoint(x: 8, y: top - label + 4))
    for (c, url) in row.1.enumerated() {
        guard let img = NSImage(contentsOf: url), let cg = img.cgImage(forProposedRect: nil, context: nil, hints: nil) else { continue }
        ctx.interpolationQuality = .high
        ctx.draw(cg, in: CGRect(x: c * cellW, y: top - label - cellH, width: cellW, height: cellH))
    }
}
guard let out = ctx.makeImage() else { exit(1) }
let rep = NSBitmapImageRep(cgImage: out)
try rep.representation(using: .jpeg, properties: [.compressionFactor: 0.85])!.write(to: URL(fileURLWithPath: args[2]))
print("лист: \(rows.count) планов → \(args[2])")
