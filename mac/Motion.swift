import AppKit

enum MotionError: LocalizedError {
    case format, pixels
    var errorDescription: String? { "动画资源不完整，请重新解压整个Kalton.app。" }
}

private struct StreamCursor {
    let bytes: Data
    var offset = 0
    mutating func take() throws -> Int {
        guard offset + 4 <= bytes.count else { throw MotionError.format }
        defer { offset += 4 }
        return bytes.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
            Int(UInt32(littleEndian: raw.loadUnaligned(fromByteOffset: offset, as: UInt32.self)))
        }
    }
}

struct Pose {
    let offset, length, top, foot: Int
    let award: CGRect
    func hitsAward(_ p: CGPoint) -> Bool {
        !award.isEmpty && award.insetBy(dx: -2, dy: -2).contains(p)
    }
}

final class MotionBank {
    static let width = 192, height = 244, byteCount = 192*244*4
    private let bytes: Data
    private let pictures = NSCache<NSNumber, NSImage>()
    private var holdingNap = false
    private let colors = CGColorSpace(name: CGColorSpace.sRGB)!
    private(set) var clips = [[Pose]]()
    private var track = [Double](repeating: 0, count: 576)

    init(directory: URL) throws {
        bytes = try Data(contentsOf: directory.appendingPathComponent("motion.dat"), options: .mappedIfSafe)
        var stream = StreamCursor(bytes: bytes)
        var hits = StreamCursor(bytes: try Data(contentsOf: directory.appendingPathComponent("stars.dat")))
        guard try stream.take() == 0x33544c4b, try hits.take() == 0x3148534b,
              try stream.take() == Self.width, try stream.take() == Self.height,
              try stream.take() == 27 else { throw MotionError.format }
        for expected in [576,183,72,108,122,104,174,128,234,216,216,216,304,360,
                         649,24,416,32,193,36,160,198,326,492,402,146,37] {
            guard try stream.take() == expected, try hits.take() == expected else { throw MotionError.format }
            var clip = [Pose]()
            for _ in 0..<expected {
                let top = try stream.take(), foot = try stream.take(), len = try stream.take()
                let box = try hits.take()
                let x = box & 255, y = (box >> 8) & 255
                let right = (box >> 16) & 255, bottom = box >> 24
                guard foot >= top, foot < Self.height, len > 0, stream.offset+len <= bytes.count,
                      right >= x, right <= Self.width, bottom >= y, bottom <= Self.height else {
                    throw MotionError.format
                }
                let rect = CGRect(x: x, y: y, width: right-x, height: bottom-y)
                clip.append(Pose(offset: stream.offset, length: len, top: top, foot: foot, award: rect))
                stream.offset += len
            }
            clips.append(clip)
        }
        guard stream.offset == bytes.count, hits.offset == hits.bytes.count else { throw MotionError.format }
        pictures.totalCostLimit = 18 * 1024 * 1024
        for i in track.indices {
            var weight = 0.0
            for j in -9...9 {
                let w = exp(-Double(j*j)/19)
                track[i] += Double(clips[0][(i+j+576)%576].foot) * w
                weight += w
            }
            track[i] /= weight
        }
        let a = 239 - 19.75 * 0.94 - track[0], b = 178 - track[288]
        for i in track.indices {
            let x = Double(min(i,576-i)), y = Double(i-288)
            track[i] += a * exp(-x*x/340) + b * exp(-y*y/340)
        }
    }

    func floorAt(_ t: Double) -> Double {
        let x = (t - floor(t)) * 576
        let i = Int(x) % 576
        return track[i] + (x - floor(x)) * (track[(i+1)%576] - track[i])
    }

    func pose(_ id: Int, _ t: Double, fast: Bool) -> Pose {
        let n = clips[id].count
        var k = min(n-1, Int(Double(n) * max(0, min(1, t)) + 1e-8))
        if !fast && k < n-1 && id != 16 && id != 18 && id != 19 && id != 26 {
            let stride = id == 0 ? 12 : (id == 7 ? 8 : 6)
            let j = k / stride * stride
            k = id == 21 && k >= 94 ? max(j,94) : j
        }
        return clips[id][k]
    }

    func decode(_ pose: Pose, red: Bool = false) throws -> Data {
        var pixels = Data(count: Self.byteCount)
        let valid = pixels.withUnsafeMutableBytes { (out: UnsafeMutableRawBufferPointer) in
            bytes.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
                kalton_decode(raw.baseAddress!.advanced(by: pose.offset), UInt32(pose.length),
                              out.baseAddress, UInt32(Self.byteCount))
            }
        }
        guard valid == 1 else { throw MotionError.pixels }
        if red {
            pixels.withUnsafeMutableBytes { (p: UnsafeMutableRawBufferPointer) in
                for row in 163..<236 {
                    for col in 6..<26 {
                        for x in [col, Self.width-1-col] {
                            let i = 4*(row*Self.width+x)
                            let w = Int(p[i+1])-Int(p[i])
                            if w >= 3 {
                                p[i+1] = UInt8(Int(p[i+1])-w*78/111)
                                p[i] = UInt8(min(Int(p[i+3]), Int(p[i])+w*39/111))
                            }
                        }
                    }
                }
            }
        }
        return pixels
    }

    func image(_ pose: Pose, red: Bool) throws -> NSImage {
        // Keep one complete 183-frame breathing cycle hot during sleep. Reset
        // the budget on wake so unrelated actions do not retain this memory.
        let sleeping = pose.offset >= clips[1][0].offset && pose.offset < clips[2][0].offset
        if sleeping != holdingNap {
            pictures.totalCostLimit = sleeping ? (clips[1].count + 4)*Self.byteCount : 18*1024*1024
            holdingNap = sleeping
        }
        let key = NSNumber(value: red ? -pose.offset : pose.offset)
        if let image = pictures.object(forKey: key) { return image }
        let pixels = try decode(pose, red: red)
        let flags = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue
        guard let provider = CGDataProvider(data: pixels as CFData),
              let cg = CGImage(width: Self.width, height: Self.height, bitsPerComponent: 8,
                               bitsPerPixel: 32, bytesPerRow: Self.width*4, space: colors,
                               bitmapInfo: CGBitmapInfo(rawValue: flags), provider: provider, decode: nil,
                               shouldInterpolate: true, intent: .defaultIntent) else { throw MotionError.pixels }
        let image = NSImage(cgImage: cg, size: NSSize(width: Self.width, height: Self.height))
        pictures.setObject(image, forKey: key, cost: Self.byteCount)
        return image
    }
}
