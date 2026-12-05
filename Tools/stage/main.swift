// A scene in a window with its options beside it, changed while it runs:
//
//   reef-stage       the options start as the screen saver has them; nothing is saved back

import AppKit
import AVFoundation
import MetalKit

final class StageView: MTKView, MTKViewDelegate {
    private var renderer: ReefRenderer?
    private(set) var scene: ReefScene?
    private var last: CFTimeInterval = 0
    var kind = SceneKind.reef { didSet { if kind != oldValue { scene = nil } } }
    var apply: ((ReefScene) -> Void)?

    func restart() { scene = nil }

    func start() {
        guard let device = device else { return }
        renderer = ReefRenderer(device: device, pixelFormat: colorPixelFormat)
        delegate = self
    }

    func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) {}

    func draw(in view: MTKView) {
        guard let renderer = renderer, let pass = currentRenderPassDescriptor, let drawable = currentDrawable else { return }
        let resized = renderer.layout(pixels: drawableSize, scale: window?.backingScaleFactor ?? 2)
        if resized || scene == nil || scene?.cols != renderer.cols || scene?.rows != renderer.rows {
            scene = ReefScene(cols: renderer.cols, rows: renderer.rows, cellAspect: renderer.cellAspect,
                              seed: UInt64.random(in: 1...UInt64.max >> 1), kind: kind)
        }
        guard let scene = scene else { return }
        let now = CACurrentMediaTime()
        let dt = last == 0 ? 1.0 / 60 : now - last
        last = now
        apply?(scene)
        scene.advance(Float(dt))
        scene.render()
        _ = renderer.draw(scene: scene, pass: pass, present: drawable)
    }
}

/// One scene's options; the reef and the aquarium each keep their own.
struct Options {
    var fish: Bool
    var crab: Bool
    var lowest: Float = 0
    var outline = false
    var fishCount = 1
    /// next to the size the scene gives them: -0.95...2
    var fishSize: Float = 0
    var crabSize: Float = 0
    /// how far the fish are from one size, either way: 0...0.5
    var fishSpread: Float = 0
}

/// A slider, what it is set to, and arrows to set it a step at a time.
final class Knob: NSObject {
    let row: NSStackView
    private let slider: NSSlider
    private let stepper = NSStepper()
    private let shown = NSTextField(labelWithString: "")
    private let step: Double
    private let format: (Float) -> String
    var onChange: (() -> Void)?

    init(_ title: String, _ range: ClosedRange<Double>, step: Double, format: @escaping (Float) -> String) {
        self.step = step
        self.format = format
        slider = NSSlider(value: 0, minValue: range.lowerBound, maxValue: range.upperBound, target: nil, action: nil)
        let label = NSTextField(labelWithString: title)
        label.widthAnchor.constraint(equalToConstant: 92).isActive = true
        shown.font = .monospacedDigitSystemFont(ofSize: NSFont.smallSystemFontSize, weight: .regular)
        shown.alignment = .right
        shown.widthAnchor.constraint(equalToConstant: 62).isActive = true
        row = NSStackView(views: [label, slider, shown, stepper])
        row.orientation = .horizontal
        row.spacing = 8
        super.init()
        slider.isContinuous = true
        slider.target = self
        slider.action = #selector(slid)
        stepper.minValue = range.lowerBound
        stepper.maxValue = range.upperBound
        stepper.increment = step
        stepper.valueWraps = false
        stepper.autorepeat = true
        stepper.target = self
        stepper.action = #selector(stepped)
    }

    var value: Float {
        get { Float((slider.doubleValue / step).rounded() * step) }
        set {
            slider.doubleValue = Double(newValue)
            stepper.doubleValue = Double(newValue)
            shown.stringValue = format(value)
        }
    }

    var isEnabled: Bool {
        get { slider.isEnabled }
        set { slider.isEnabled = newValue; stepper.isEnabled = newValue }
    }

    @objc private func slid() { value = value; onChange?() }
    @objc private func stepped() { value = Float(stepper.doubleValue); onChange?() }
}

/// The ambient loop, from the file in Resources: there is no bundle to look it up in.
final class Sound {
    private let player: AVAudioPlayer? = {
        let exe = URL(fileURLWithPath: CommandLine.arguments[0]).resolvingSymlinksInPath()
        let url = exe.deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("Resources/ambient.m4a")
        let p = try? AVAudioPlayer(contentsOf: url)
        p?.numberOfLoops = -1
        return p
    }()

    func set(on: Bool, volume: Float) {
        guard let p = player else { return }
        if on && !p.isPlaying {
            p.volume = 0
            p.play()
        }
        if on { p.setVolume(volume, fadeDuration: 0.3) } else if p.isPlaying { p.pause() }
    }
}

final class Panel: NSObject {
    let view: NSView
    private let stage: StageView
    private let sound = Sound()
    private var reef = Options(fish: Settings.fish, crab: Settings.crab, lowest: Settings.lowest, outline: Settings.outline)
    private var tank = Options(fish: Settings.tankFish, crab: Settings.tankCrab, outline: Settings.tankOutline)
    private var hud = Settings.hud

    private let musicBox = NSButton(checkboxWithTitle: "Play ambient music", target: nil, action: nil)
    private let volume = Knob("Volume", 0...1, step: 0.01) { String(format: "%.0f%%", $0 * 100) }
    private let hudBox = NSButton(checkboxWithTitle: "Show the status line", target: nil, action: nil)
    private let sceneMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let sceneBox = NSBox()
    private let fishBox = NSButton(checkboxWithTitle: "Fish", target: nil, action: nil)
    private let countMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let lowest = Knob("Fish's lowest", 0...1, step: 0.01) { String(format: "%.2f", $0) }
    private let fishSize = Knob("Fish size", -0.95...2, step: 0.001) { String(format: "%+.1f%%", $0 * 100) }
    private let spread = Knob("Size spread", 0...0.5, step: 0.001) { String(format: "±%.1f%%", $0 * 100) }
    private let crabBox = NSButton(checkboxWithTitle: "Crab", target: nil, action: nil)
    private let legsMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let crabSize = Knob("Crab size", -0.95...2, step: 0.001) { String(format: "%+.1f%%", $0 * 100) }

    init(stage: StageView, width: CGFloat) {
        self.stage = stage
        view = NSView(frame: NSRect(x: 0, y: 0, width: width, height: 100))
        super.init()

        sceneMenu.addItems(withTitles: ["Reef", "Aquarium", "Aquarium v2"])
        sceneMenu.selectItem(at: Settings.scene == .aquarium ? 1 : (Settings.scene == .aquarium2 ? 2 : 0))
        legsMenu.addItems(withTitles: ["Outlined", "Strokes"])
        countMenu.addItems(withTitles: (1...5).map(String.init))
        for c in [musicBox, hudBox, sceneMenu, fishBox, countMenu, crabBox, legsMenu] as [NSControl] {
            c.target = self
            c.action = #selector(changed)
        }
        for k in [volume, lowest, fishSize, spread, crabSize] {
            k.onChange = { [weak self] in self?.changed(nil) }
        }
        musicBox.state = Settings.music ? .on : .off
        volume.value = Settings.volume
        hudBox.state = hud ? .on : .off

        func row(_ title: String, _ control: NSView) -> NSStackView {
            let l = NSTextField(labelWithString: title)
            l.widthAnchor.constraint(equalToConstant: 92).isActive = true
            let r = NSStackView(views: [l, control])
            r.orientation = .horizontal
            r.spacing = 8
            return r
        }
        func column(_ views: [NSView], spacing: CGFloat) -> NSStackView {
            let s = NSStackView(views: views)
            s.orientation = .vertical
            s.alignment = .leading
            s.spacing = spacing
            return s
        }
        let heading = NSTextField(labelWithString: "ASCII Reef")
        heading.font = .boldSystemFont(ofSize: 14)
        let sceneRow = row("Scene", sceneMenu)
        let countRow = row("How many", countMenu)
        let legsRow = row("Crab's legs", legsMenu)
        let reset = NSButton(title: "Sizes to 0%", target: self, action: #selector(resetSizes))
        reset.bezelStyle = .rounded
        let again = NSButton(title: "Start over", target: self, action: #selector(restart))
        again.bezelStyle = .rounded

        // what the scene picked has of its own, and changes when the scene does
        let inner = column([fishBox, countRow, lowest.row, fishSize.row, spread.row, line(),
                            crabBox, legsRow, crabSize.row, line(), reset], spacing: 10)
        inner.translatesAutoresizingMaskIntoConstraints = false
        sceneBox.titleFont = .boldSystemFont(ofSize: NSFont.smallSystemFontSize)
        sceneBox.contentViewMargins = NSSize(width: 10, height: 10)
        sceneBox.contentView?.addSubview(inner)
        if let host = sceneBox.contentView {
            NSLayoutConstraint.activate([
                inner.leadingAnchor.constraint(equalTo: host.leadingAnchor),
                inner.trailingAnchor.constraint(equalTo: host.trailingAnchor),
                inner.topAnchor.constraint(equalTo: host.topAnchor),
                inner.bottomAnchor.constraint(equalTo: host.bottomAnchor),
            ])
        }

        let stack = column([heading, musicBox, volume.row, hudBox, line(), sceneRow, sceneBox, again], spacing: 12)
        stack.setCustomSpacing(6, after: sceneRow)
        stack.edgeInsets = NSEdgeInsets(top: 18, left: 16, bottom: 18, right: 16)
        stack.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            stack.topAnchor.constraint(equalTo: view.topAnchor),
        ])
        for r in [volume.row, sceneRow, sceneBox] {
            r.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -32).isActive = true
        }
        for r in inner.arrangedSubviews where r is NSStackView || r is NSBox {
            r.widthAnchor.constraint(equalTo: inner.widthAnchor).isActive = true
        }
        stage.apply = { [weak self] in self?.apply(to: $0) }
        load()
        sound.set(on: musicBox.state == .on, volume: volume.value)
    }

    private func line() -> NSView {
        let b = NSBox()
        b.boxType = .separator
        return b
    }

    private var isTank: Bool { sceneMenu.indexOfSelectedItem >= 1 }

    /// What the controls show, from the options of the scene picked.
    private func load() {
        let o = isTank ? tank : reef
        stage.kind = [.reef, .aquarium, .aquarium2][max(sceneMenu.indexOfSelectedItem, 0)]
        sceneBox.title = sceneMenu.titleOfSelectedItem ?? "Reef"
        fishBox.state = o.fish ? .on : .off
        crabBox.state = o.crab ? .on : .off
        countMenu.selectItem(at: o.fishCount - 1)
        legsMenu.selectItem(at: o.outline ? 0 : 1)
        lowest.value = o.lowest
        fishSize.value = o.fishSize
        spread.value = o.fishSpread
        crabSize.value = o.crabSize
        lowest.row.isHidden = isTank
        enable()
    }

    private func enable() {
        let o = isTank ? tank : reef
        volume.isEnabled = musicBox.state == .on
        for k in [lowest, fishSize, spread] { k.isEnabled = o.fish }
        countMenu.isEnabled = o.fish
        spread.isEnabled = o.fish && o.fishCount > 1
        crabSize.isEnabled = o.crab
        legsMenu.isEnabled = o.crab
    }

    @objc private func changed(_ sender: NSControl?) {
        if sender === sceneMenu { load(); return }
        hud = hudBox.state == .on
        sound.set(on: musicBox.state == .on, volume: volume.value)
        var o = isTank ? tank : reef
        o.fish = fishBox.state == .on
        o.crab = crabBox.state == .on
        o.outline = legsMenu.indexOfSelectedItem == 0
        o.fishCount = countMenu.indexOfSelectedItem + 1
        o.lowest = lowest.value
        o.fishSize = fishSize.value
        o.fishSpread = spread.value
        o.crabSize = crabSize.value
        if isTank { tank = o } else { reef = o }
        enable()
    }

    @objc private func resetSizes() {
        if isTank {
            tank.fishSize = 0; tank.crabSize = 0; tank.fishSpread = 0
        } else {
            reef.fishSize = 0; reef.crabSize = 0; reef.fishSpread = 0
        }
        load()
    }

    @objc private func restart() {
        stage.restart()
    }

    private func apply(to scene: ReefScene) {
        let o = scene.kind.isTank ? tank : reef
        scene.showHUD = hud
        scene.lowest = o.lowest
        scene.showFish = o.fish
        scene.showCrab = o.crab
        scene.crab.outlinedLegs = o.outline
        scene.fishCount = o.fishCount
        scene.fishScale = 1 + o.fishSize
        scene.fishSpread = o.fishSpread
        scene.crabScale = 1 + o.crabSize
    }
}

final class Closer: NSObject, NSWindowDelegate {
    func windowWillClose(_ notification: Notification) { NSApp.terminate(nil) }
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let side: CGFloat = 340
let rect = NSRect(x: 0, y: 0, width: 1180 + side, height: 740)
let window = NSWindow(contentRect: rect, styleMask: [.titled, .closable, .resizable, .miniaturizable],
                      backing: .buffered, defer: false)
window.title = "ASCII Reef: stage"
window.contentMinSize = NSSize(width: side + 480, height: 520)
let content = NSView(frame: rect)
let stage = StageView(frame: NSRect(x: 0, y: 0, width: rect.width - side, height: rect.height),
                      device: MTLCreateSystemDefaultDevice())
stage.autoresizingMask = [.width, .height]
stage.colorPixelFormat = .bgra8Unorm
stage.preferredFramesPerSecond = 30
stage.start()
let panel = Panel(stage: stage, width: side)
panel.view.frame = NSRect(x: rect.width - side, y: 0, width: side, height: rect.height)
panel.view.autoresizingMask = [.minXMargin, .height]
content.addSubview(stage)
content.addSubview(panel.view)
window.contentView = content
let closer = Closer()
window.delegate = closer
window.center()
window.makeKeyAndOrderFront(nil)
app.activate(ignoringOtherApps: true)
app.run()
