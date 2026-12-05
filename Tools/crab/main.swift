// The crab on its own, close up:
//
//   reef-crab        1: legs outlined and filled or drawn as strokes, 2: restless in fits or still, q: quit

import AppKit
import MetalKit

final class CrabView: MTKView, MTKViewDelegate {
    private var renderer: ReefRenderer?
    private var scene: ReefScene?
    private var last: CFTimeInterval = 0
    private var outlined = true, lively = true

    override var acceptsFirstResponder: Bool { true }

    func start() {
        guard let device = device else { return }
        renderer = ReefRenderer(device: device, pixelFormat: colorPixelFormat)
        delegate = self
    }

    override func keyDown(with event: NSEvent) {
        switch event.charactersIgnoringModifiers {
        case "1": outlined.toggle()
        case "2": lively.toggle()
        case "q": NSApp.terminate(nil)
        default: super.keyDown(with: event)
        }
    }

    func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) {}

    func draw(in view: MTKView) {
        guard let renderer = renderer, let pass = currentRenderPassDescriptor, let drawable = currentDrawable else { return }
        let resized = renderer.layout(pixels: drawableSize, scale: window?.backingScaleFactor ?? 2)
        if resized || scene == nil || scene?.cols != renderer.cols || scene?.rows != renderer.rows {
            scene = ReefScene(cols: renderer.cols, rows: renderer.rows, cellAspect: renderer.cellAspect,
                              seed: 7, crabOnly: true)
        }
        guard let scene = scene else { return }
        let now = CACurrentMediaTime()
        let dt = last == 0 ? 1.0 / 60 : now - last
        last = now
        scene.crab.outlinedLegs = outlined
        scene.crab.lively = lively
        func word(_ on: Bool) -> String { on ? "ON " : "off" }
        scene.hudText = "[1] legs outlined and filled: \(word(outlined))   [2] restless in fits: \(word(lively))   [q] quit"
        scene.advance(Float(dt))
        scene.render()
        _ = renderer.draw(scene: scene, pass: pass, present: drawable)
    }
}

final class Closer: NSObject, NSWindowDelegate {
    func windowWillClose(_ notification: Notification) { NSApp.terminate(nil) }
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let rect = NSRect(x: 0, y: 0, width: 1180, height: 720)
let window = NSWindow(contentRect: rect, styleMask: [.titled, .closable, .resizable, .miniaturizable],
                      backing: .buffered, defer: false)
window.title = "ASCII Reef: the crab"
let view = CrabView(frame: rect, device: MTLCreateSystemDefaultDevice())
view.colorPixelFormat = .bgra8Unorm
view.preferredFramesPerSecond = 30
view.start()
window.contentView = view
let closer = Closer()
window.delegate = closer
window.center()
window.makeKeyAndOrderFront(nil)
window.makeFirstResponder(view)
app.activate(ignoringOtherApps: true)
app.run()
