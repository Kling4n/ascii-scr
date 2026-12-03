// Renders frames of the scene off screen: a PNG to look at, or plain text.
//
//   reef-render [--size 1512x982] [--scale 2] [--times 5,12,30] [--seed 7]
//               [--out frame.png] [--text] [--no-hud]

import AppKit
import ImageIO
import Metal
import UniformTypeIdentifiers

var width = 1512, height = 982
var scale: CGFloat = 2
var times: [Float] = [8]
var seed: UInt64 = 7
var out = "frame.png"
var asText = false
var hud = true

var args = Array(CommandLine.arguments.dropFirst())
while !args.isEmpty {
    let a = args.removeFirst()
    func value() -> String { args.isEmpty ? "" : args.removeFirst() }
    switch a {
    case "--size":
        let p = value().split(separator: "x").compactMap { Int($0) }
        if p.count == 2 { width = p[0]; height = p[1] }
    case "--scale": scale = CGFloat(Double(value()) ?? 2)
    case "--times": times = value().split(separator: ",").compactMap { Float($0) }
    case "--seed": seed = UInt64(value()) ?? 7
    case "--out": out = value()
    case "--text": asText = true
    case "--no-hud": hud = false
    default:
        FileHandle.standardError.write("unknown option \(a)\n".data(using: .utf8)!)
        exit(2)
    }
}

guard let device = MTLCreateSystemDefaultDevice(),
      let renderer = ReefRenderer(device: device, pixelFormat: .bgra8Unorm)
else {
    FileHandle.standardError.write("no Metal device\n".data(using: .utf8)!)
    exit(1)
}

let pw = Int(CGFloat(width) * scale), ph = Int(CGFloat(height) * scale)
renderer.layout(pixels: CGSize(width: pw, height: ph), scale: scale)
let scene = ReefScene(cols: renderer.cols, rows: renderer.rows, cellAspect: renderer.cellAspect, seed: seed)
scene.showHUD = hud
FileHandle.standardError.write("grid \(renderer.cols)x\(renderer.rows), cell \(renderer.cellW)x\(renderer.cellH) px\n".data(using: .utf8)!)

let td = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: pw, height: ph, mipmapped: false)
td.usage = [.renderTarget, .shaderRead]
td.storageMode = .shared
let target = device.makeTexture(descriptor: td)!

var now: Float = 0
var spent: Double = 0
var frames = 0
for (index, t) in times.sorted().enumerated() {
    while now < t {
        scene.advance(1 / 30)
        now += 1 / 30
        // render every frame too, to time the whole path
        let t0 = CFAbsoluteTimeGetCurrent()
        scene.render()
        spent += CFAbsoluteTimeGetCurrent() - t0
        frames += 1
    }
    scene.render()
    if asText {
        print(scene.text())
        continue
    }
    let pass = MTLRenderPassDescriptor()
    pass.colorAttachments[0].texture = target
    pass.colorAttachments[0].loadAction = .clear
    pass.colorAttachments[0].storeAction = .store
    guard let cmd = renderer.draw(scene: scene, pass: pass, present: nil) else {
        FileHandle.standardError.write("draw failed\n".data(using: .utf8)!)
        exit(1)
    }
    cmd.waitUntilCompleted()

    var pixels = [UInt8](repeating: 0, count: pw * ph * 4)
    target.getBytes(&pixels, bytesPerRow: pw * 4, from: MTLRegionMake2D(0, 0, pw, ph), mipmapLevel: 0)
    let info = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.noneSkipFirst.rawValue
    let image = pixels.withUnsafeMutableBytes { raw -> CGImage? in
        CGContext(data: raw.baseAddress, width: pw, height: ph, bitsPerComponent: 8, bytesPerRow: pw * 4,
                  space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: info)?.makeImage()
    }
    var path = out
    if times.count > 1 {
        let url = URL(fileURLWithPath: out)
        let stem = url.deletingPathExtension().path
        path = "\(stem)_\(index).\(url.pathExtension.isEmpty ? "png" : url.pathExtension)"
    }
    guard let image = image,
          let dest = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, UTType.png.identifier as CFString, 1, nil)
    else { exit(1) }
    CGImageDestinationAddImage(dest, image, nil)
    CGImageDestinationFinalize(dest)
    FileHandle.standardError.write("wrote \(path) (t=\(t))\n".data(using: .utf8)!)
}
if frames > 0 {
    FileHandle.standardError.write(String(format: "scene: %.2f ms per frame\n", spent / Double(frames) * 1000).data(using: .utf8)!)
}
