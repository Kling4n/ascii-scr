import AppKit
import os

private let stageLog = Logger(subsystem: "com.a0s.AsciiReef", category: "options")

/// A scene as the saver draws it, with the options as they are at the moment.
final class StageView: NSView {
    private let canvas: SurfaceCanvas?
    private var scene: ReefScene?
    private var last: CFTimeInterval = 0
    private var timer: Timer?
    var kind = SceneKind.reef { didSet { if kind != oldValue { scene = nil } } }
    /// Told the width in pixels of a character at the default size, once it is known and when it changes.
    var onBaseCell: ((Int) -> Void)?
    private var baseCell = 0

    override init(frame: NSRect) {
        canvas = SurfaceCanvas(size: frame.size)
        super.init(frame: frame)
        if let canvas = canvas {
            canvas.autoresizingMask = [.width, .height]
            addSubview(canvas)
        }
    }

    required init?(coder: NSCoder) { nil }

    func restart() { scene = nil }

    func run() {
        guard timer == nil else { return }
        last = 0
        let t = Timer(timeInterval: 1.0 / 30, repeats: true) { [weak self] _ in self?.frame() }
        // a slider being dragged must not stop the picture
        RunLoop.main.add(t, forMode: .common)
        timer = t
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    private func frame() {
        guard let canvas = canvas, let resized = canvas.layout(charSize: Settings.charSize) else { return }
        let renderer = canvas.renderer
        if renderer.baseW != baseCell {
            baseCell = renderer.baseW
            onBaseCell?(baseCell)
        }
        if resized || scene == nil || scene?.cols != renderer.cols || scene?.rows != renderer.rows {
            scene = ReefScene(cols: renderer.cols, rows: renderer.rows, cellAspect: renderer.cellAspect,
                              seed: UInt64.random(in: 1...UInt64.max >> 1), kind: kind, density: renderer.density,
                              scattered: true)
        }
        guard let scene = scene else { return }
        let now = CACurrentMediaTime()
        let dt = last == 0 ? 1.0 / 30 : now - last
        last = now
        scene.showHUD = Settings.hud
        scene.fps = canvas.fps
        Settings.options(for: kind).apply(to: scene)
        scene.advance(Float(dt))
        scene.render()
        _ = canvas.show(scene)
    }
}

/// A slider, what it is set to, and arrows to set it a step at a time.
final class Knob: NSObject {
    let row: NSStackView
    private let slider: NSSlider
    private let stepper = NSStepper()
    private let shown = NSTextField(labelWithString: "")
    private var step: Double
    private let format: (Float) -> String
    var onChange: (() -> Void)?

    init(_ title: String, _ range: ClosedRange<Double>, step: Double, format: @escaping (Float) -> String) {
        self.step = step
        self.format = format
        slider = NSSlider(value: 0, minValue: range.lowerBound, maxValue: range.upperBound, target: nil, action: nil)
        let label = NSTextField(labelWithString: title)
        label.widthAnchor.constraint(equalToConstant: StageControls.labelWidth).isActive = true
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

    /// Another range and another step for the slider and the arrows; what it is set to stays.
    func set(range: ClosedRange<Double>, step: Double) {
        let now = slider.doubleValue
        self.step = step
        slider.minValue = range.lowerBound
        slider.maxValue = range.upperBound
        stepper.minValue = range.lowerBound
        stepper.maxValue = range.upperBound
        stepper.increment = step
        slider.doubleValue = now
        stepper.doubleValue = now
    }

    var isEnabled: Bool {
        get { slider.isEnabled }
        set { slider.isEnabled = newValue; stepper.isEnabled = newValue }
    }

    @objc private func slid() { value = value; onChange?() }
    @objc private func stepped() { value = Float(stepper.doubleValue); value = value; onChange?() }
}

/// The options in a column: what holds for the saver as a whole, then what
/// the scene on show has of its own. Every change is saved as it is made.
final class StageControls: NSObject {
    static let labelWidth: CGFloat = 92
    static let width: CGFloat = 340

    let view = NSView(frame: NSRect(x: 0, y: 0, width: StageControls.width, height: 100))
    private(set) var minHeight: CGFloat = 0
    private let stage: StageView
    private var holdsMusic = false
    var onChange: (() -> Void)?
    var onDone: (() -> Void)?
    var onZoom: (() -> Void)?

    private let musicBox = NSButton(checkboxWithTitle: "Play ambient music", target: nil, action: nil)
    private let volume = Knob("Volume", 0...1, step: 0.01) { String(format: "%.0f%%", $0 * 100) }
    private let hudBox = NSButton(checkboxWithTitle: "Show the status line", target: nil, action: nil)
    private let charSize = Knob("Character size", Double(Settings.charSizes.lowerBound)...Double(Settings.charSizes.upperBound),
                                step: 0.05) { String(format: "%.0f%%", $0 * 100) }
    private let sceneMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let shownTabs = NSSegmentedControl(labels: ["Reef", "Aquarium"], trackingMode: .selectOne, target: nil, action: nil)
    private let fishBox = NSButton(checkboxWithTitle: "Fish", target: nil, action: nil)
    private let countMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let lowest = Knob("Fish's lowest", 0...1, step: 0.01) { String(format: "%.2f", $0) }
    private let fishSize = Knob("Fish size", -0.95...2, step: 0.001) { String(format: "%+.1f%%", $0 * 100) }
    private let spread = Knob("Size spread", 0...0.5, step: 0.001) { String(format: "±%.1f%%", $0 * 100) }
    private let crabBox = NSButton(checkboxWithTitle: "Crab", target: nil, action: nil)
    private let legsMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let crabSize = Knob("Crab size", -0.95...2, step: 0.001) { String(format: "%+.1f%%", $0 * 100) }

    init(stage: StageView) {
        self.stage = stage
        super.init()

        sceneMenu.addItems(withTitles: ["Reef", "Aquarium", "Random"])
        sceneMenu.toolTip = "What the screen saver shows: the reef with the anemone, the aquarium, "
            + "or one of the two picked each time it starts."
        shownTabs.toolTip = "The scene shown here, and the one the options below belong to."
        legsMenu.addItems(withTitles: ["Outlined", "Strokes"])
        legsMenu.toolTip = "How the crab's legs are drawn: with an outline and a filling, like its claws, "
            + "or as strokes that run along them."
        countMenu.addItems(withTitles: (1...5).map(String.init))
        lowest.row.toolTip = "How far down the fish swims, as a share of its highest level: "
            + "0.00 lets it go all the way down, 1.00 keeps it at the top."
        for c in [musicBox, hudBox, sceneMenu, shownTabs, fishBox, countMenu, crabBox, legsMenu] as [NSControl] {
            c.target = self
            c.action = #selector(changed)
        }
        charSize.row.toolTip = "The size of the characters. Smaller characters draw the scene "
            + "on a finer grid, with more columns and rows, and take more work; larger ones a coarser grid. "
            + "Each step is one pixel of a character's width."
        for k in [volume, lowest, fishSize, spread, crabSize] {
            k.onChange = { [weak self] in self?.changed(nil) }
        }
        charSize.onChange = { [weak self] in
            guard let self = self else { return }
            Settings.charSize = self.charSize.value
            self.onChange?()
        }
        // characters are a whole number of pixels wide: the slider stops at each width there is, from 2 pixels
        // to twice the default, and nowhere between, so every stop is another grid and 100% is one of them
        stage.onBaseCell = { [weak self] px in
            let all = Settings.charSizes
            self?.charSize.set(range: max(2 / Double(px), Double(all.lowerBound))...Double(all.upperBound), step: 1 / Double(px))
        }

        func row(_ title: String, _ control: NSView) -> NSStackView {
            let l = NSTextField(labelWithString: title)
            l.widthAnchor.constraint(equalToConstant: StageControls.labelWidth).isActive = true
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
        func line() -> NSView {
            let b = NSBox()
            b.boxType = .separator
            return b
        }
        func button(_ title: String, _ action: Selector) -> NSButton {
            let b = NSButton(title: title, target: self, action: action)
            b.bezelStyle = .rounded
            return b
        }
        let heading = NSTextField(labelWithString: "ASCII Reef")
        heading.font = .boldSystemFont(ofSize: 14)
        let sceneRow = row("Screen saver", sceneMenu)
        let shownRow = row("Shown here", shownTabs)
        let countRow = row("How many", countMenu)
        let legsRow = row("Crab's legs", legsMenu)
        let done = button("Done", #selector(finish))
        done.keyEquivalent = "\r"
        let zoom = button("Zoom", #selector(zoom))
        zoom.toolTip = "Fills the screen with this window, or puts it back as it was."
        let buttons = NSStackView(views: [button("Start over", #selector(restart)), zoom, NSView(), done])
        buttons.orientation = .horizontal

        // what the scene on show has of its own; it changes when the scene does
        let inner = column([fishBox, countRow, lowest.row, fishSize.row, spread.row, line(),
                            crabBox, legsRow, crabSize.row, line(), button("Sizes to 0%", #selector(resetSizes))],
                           spacing: 10)
        inner.translatesAutoresizingMaskIntoConstraints = false
        let sceneBox = NSBox()
        sceneBox.titlePosition = .noTitle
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

        let stack = column([heading, musicBox, volume.row, hudBox, charSize.row, sceneRow, line(), shownRow, sceneBox, buttons],
                           spacing: 12)
        stack.setCustomSpacing(6, after: shownRow)
        stack.edgeInsets = NSEdgeInsets(top: 18, left: 16, bottom: 18, right: 16)
        stack.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            stack.topAnchor.constraint(equalTo: view.topAnchor),
        ])
        for r in stack.arrangedSubviews where r is NSStackView || r is NSBox {
            r.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -32).isActive = true
        }
        for r in inner.arrangedSubviews where r is NSStackView || r is NSBox {
            r.widthAnchor.constraint(equalTo: inner.widthAnchor).isActive = true
        }
        minHeight = stack.fittingSize.height
    }

    private var kind: SceneKind { shownTabs.selectedSegment == 1 ? .aquarium : .reef }

    /// What the controls show, from what is saved. The scene on show is the
    /// one the saver is set to, and stays as it is when that is "Random".
    func load() {
        musicBox.state = Settings.music ? .on : .off
        volume.value = Settings.volume
        hudBox.state = Settings.hud ? .on : .off
        charSize.value = Settings.charSize
        let choice = Settings.scene
        sceneMenu.selectItem(at: SceneChoice.allCases.firstIndex(of: choice) ?? 2)
        if choice != .random || shownTabs.selectedSegment < 0 {
            shownTabs.selectedSegment = choice == .aquarium ? 1 : 0
        }
        loadScene()
    }

    private func loadScene() {
        let o = Settings.options(for: kind)
        stage.kind = kind
        fishBox.state = o.fish ? .on : .off
        crabBox.state = o.crab ? .on : .off
        countMenu.selectItem(at: o.fishCount - 1)
        legsMenu.selectItem(at: o.outline ? 0 : 1)
        lowest.value = o.lowest
        fishSize.value = o.fishSize
        spread.value = o.fishSpread
        crabSize.value = o.crabSize
        lowest.row.isHidden = kind == .aquarium
        enable()
    }

    private func enable() {
        let o = Settings.options(for: kind)
        volume.isEnabled = Settings.music
        for k in [lowest, fishSize] { k.isEnabled = o.fish }
        countMenu.isEnabled = o.fish
        spread.isEnabled = o.fish && o.fishCount > 1
        crabSize.isEnabled = o.crab
        legsMenu.isEnabled = o.crab
    }

    @objc private func changed(_ sender: NSControl?) {
        if sender === sceneMenu {
            Settings.scene = SceneChoice.allCases[max(sceneMenu.indexOfSelectedItem, 0)]
            load()
        } else if sender === shownTabs {
            loadScene()
        } else {
            Settings.music = musicBox.state == .on
            Settings.volume = volume.value
            Settings.hud = hudBox.state == .on
            var o = Settings.options(for: kind)
            o.fish = fishBox.state == .on
            o.crab = crabBox.state == .on
            o.outline = legsMenu.indexOfSelectedItem == 0
            o.fishCount = countMenu.indexOfSelectedItem + 1
            if kind != .aquarium { o.lowest = lowest.value }
            o.fishSize = fishSize.value
            o.fishSpread = spread.value
            o.crabSize = crabSize.value
            Settings.set(o, for: kind)
            enable()
            sound(on: true)
        }
        onChange?()
    }

    @objc private func resetSizes() {
        var o = Settings.options(for: kind)
        o.fishSize = 0
        o.crabSize = 0
        o.fishSpread = 0
        Settings.set(o, for: kind)
        loadScene()
        onChange?()
    }

    @objc private func restart() { stage.restart() }

    @objc private func finish() { onDone?() }

    @objc private func zoom() { onZoom?() }

    /// The music plays while the window is open, so the volume can be set by ear.
    func sound(on: Bool) {
        let wanted = on && Settings.music
        if wanted && !holdsMusic {
            holdsMusic = true
            Music.shared.acquire(volume: Settings.volume)
        } else if !wanted && holdsMusic {
            holdsMusic = false
            Music.shared.release()
        } else if wanted {
            Music.shared.setVolume(Settings.volume)
        }
    }
}

/// What "Options…" opens: a window with a scene running in it and the options
/// beside it. It can be resized and zoomed, and what is changed shows at once.
final class Stage: NSObject, NSWindowDelegate {
    /// What the host gets to begin as a sheet. It is never seen: the options
    /// are too large for a sheet, and on macOS 26, once the Screen Saver
    /// sheet of System Settings has been opened a second time, a sheet the
    /// host begins never reaches the screen and blocks "Options…" for as long
    /// as it is not ended.
    private let sheet = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1, height: 1), styleMask: [.titled],
                                 backing: .buffered, defer: true)
    private let panel: NSPanel
    private let view: StageView
    private let controls: StageControls
    private var watch: Timer?
    private var asked = 0
    private var unzoomed: NSRect?
    /// The windows of System Settings as they were when "Options…" was
    /// pressed: later the list has windows of ours in it as well.
    private var under: [(id: Int, frame: NSRect)] = []
    var onChange: (() -> Void)? {
        get { controls.onChange }
        set { controls.onChange = newValue }
    }

    override init() {
        let side = StageControls.width
        let rect = NSRect(x: 0, y: 0, width: 1180 + side, height: 740)
        view = StageView(frame: NSRect(x: 0, y: 0, width: rect.width - side, height: rect.height))
        view.autoresizingMask = [.width, .height]
        controls = StageControls(stage: view)
        controls.view.frame = NSRect(x: rect.width - side, y: 0, width: side, height: rect.height)
        controls.view.autoresizingMask = [.minXMargin, .height]
        let content = NSView(frame: rect)
        content.addSubview(view)
        content.addSubview(controls.view)

        // the host process is not the active application, and must not become it
        panel = NSPanel(contentRect: rect, styleMask: [.titled, .closable, .resizable, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        panel.title = "ASCII Reef"
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.contentMinSize = NSSize(width: side + 480, height: max(controls.minHeight, 520))
        panel.contentView = content
        super.init()
        panel.delegate = self
        controls.onDone = { [weak self] in self?.close() }
        controls.onZoom = { [weak self] in self?.zoom() }

        sheet.isReleasedWhenClosed = false
        sheet.alphaValue = 0
        sheet.hasShadow = false
        sheet.ignoresMouseEvents = true
    }

    /// Returns the window to hand to the host and opens the options once
    /// the host is done with it.
    func prepare() -> NSWindow {
        asked += 1
        if !panel.isVisible { under = Stage.settingsWindows() }
        endSheet(tries: 12, asked: asked)
        return sheet
    }

    /// The panel is shown through System Settings: to the system it is one
    /// of that application's windows, at no level of ours, and it cannot be
    /// brought forward once it is on screen. So it waits until the host has
    /// begun the sheet and the sheet has been ended, or until it is plain
    /// that no sheet is coming: shown earlier, it ends up under the windows
    /// of System Settings.
    private func endSheet(tries: Int, asked: Int) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            guard let self = self, asked == self.asked else { return }
            if let parent = self.sheet.sheetParent {
                parent.endSheet(self.sheet)
                self.sheet.orderOut(nil)
            } else if tries > 0 {
                return self.endSheet(tries: tries - 1, asked: asked)
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) { [weak self] in
                guard let self = self, asked == self.asked else { return }
                self.open()
            }
        }
    }

    private func open() {
        controls.load()
        if !panel.isVisible {
            let screen = NSScreen.screens.first { s in under.first.map { s.frame.contains(NSPoint(x: $0.frame.midX, y: $0.frame.midY)) } ?? false }
                ?? NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
            if let area = screen?.visibleFrame {
                var frame = panel.frame
                frame.size.width = min(frame.width, area.width - 40)
                frame.size.height = min(frame.height, area.height - 40)
                frame.origin = NSPoint(x: area.midX - frame.width / 2, y: area.midY - frame.height / 2)
                panel.setFrame(frame, display: true)
            }
            // nothing tells the saver that the Screen Saver sheet of System
            // Settings, or its main window, has been closed
            let ids = under.map(\.id)
            watch?.invalidate()
            watch = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
                let now = Set(Stage.settingsWindows().map(\.id))
                if !ids.allSatisfy(now.contains) { self?.close() }
            }
        }
        panel.orderFrontRegardless()
        panel.makeKey()
        view.run()
        controls.sound(on: true)
        stageLog.info("options shown")
    }

    func close() {
        panel.close()
    }

    /// The zoom button of the title bar is switched off in a host that is
    /// not an application of its own, which is what System Settings uses.
    private func zoom() {
        guard let area = panel.screen?.visibleFrame else { return }
        if let frame = unzoomed {
            unzoomed = nil
            panel.setFrame(frame, display: true, animate: true)
        } else {
            unzoomed = panel.frame
            panel.setFrame(area, display: true, animate: true)
        }
    }

    func windowWillClose(_ notification: Notification) {
        watch?.invalidate()
        watch = nil
        view.stop()
        controls.sound(on: false)
    }

    /// The windows of System Settings on screen, front to back, in Cocoa coordinates.
    private static func settingsWindows() -> [(id: Int, frame: NSRect)] {
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        let top = NSScreen.screens.first?.frame.maxY ?? 0
        let pids = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.systempreferences")
            .map { Int($0.processIdentifier) }
        return all.compactMap { w in
            guard let pid = w[kCGWindowOwnerPID as String] as? Int, pids.contains(pid),
                  (w[kCGWindowLayer as String] as? Int) == 0,
                  let id = w[kCGWindowNumber as String] as? Int,
                  let bounds = w[kCGWindowBounds as String] as? NSDictionary,
                  let r = CGRect(dictionaryRepresentation: bounds) else { return nil }
            return (id, NSRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height))
        }
    }
}
