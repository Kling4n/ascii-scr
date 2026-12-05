import AppKit
import ScreenSaver
import os

private let settingsLog = Logger(subsystem: "com.a0s.AsciiReef", category: "options")

/// What the user can change in "Options…".
///
/// Kept in a small property list of our own, not in ScreenSaverDefaults. The
/// saver runs inside the sandboxed legacyScreenSaver, and on macOS 26 the
/// preferences it gets there come up empty whatever was written to them, so
/// "Play ambient music" was never seen as off. A file in Application Support
/// is something both the options sheet and the saver itself can read back.
/// Which scene the saver shows: one of them every time, or any at random.
enum SceneChoice: String, CaseIterable {
    case reef, aquarium, aquarium2, random
}

enum Settings {
    static let module = "com.a0s.AsciiReef"

    private struct Values: Equatable {
        var music = true
        var volume: Float = 0.6
        var hud = true
        /// The lowest level the fish swims at, as a share of the highest:
        /// 0 lets it go all the way down, 1 keeps it at the top.
        var lowest: Float = 0
        var fish = true
        var crab = true
        var outline = false
        var scene = SceneChoice.random.rawValue
        /// who lives in the aquarium; `fish` and `crab` are for the reef
        var tankFish = false
        var tankCrab = true
        var tankOutline = false

        /// Whatever `source` has a value for replaces what is here.
        mutating func take(_ source: (String) -> Any?) {
            // one choice of legs used to hold for both scenes
            if let v = source("outline") as? Bool { tankOutline = v }
            if let v = source("tankOutline") as? Bool { tankOutline = v }
            if let v = source("music") as? Bool { music = v }
            if let v = source("volume") as? NSNumber { volume = v.floatValue }
            if let v = source("hud") as? Bool { hud = v }
            if let v = source("lowest") as? NSNumber { lowest = v.floatValue }
            if let v = source("fish") as? Bool { fish = v }
            if let v = source("crab") as? Bool { crab = v }
            if let v = source("outline") as? Bool { outline = v }
            if let v = source("scene") as? String { scene = v }
            if let v = source("tankFish") as? Bool { tankFish = v }
            if let v = source("tankCrab") as? Bool { tankCrab = v }
        }
    }

    /// `~/Library/Application Support/com.a0s.AsciiReef/settings.plist`.
    /// Inside the sandbox "~" is the host's container,
    /// `~/Library/Containers/com.apple.ScreenSaver.Engine.legacyScreenSaver/Data`,
    /// the one place the saver is allowed to write to.
    static let file: URL = {
        let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? URL(fileURLWithPath: NSHomeDirectory()).appendingPathComponent("Library/Application Support")
        return support.appendingPathComponent(module).appendingPathComponent("settings.plist")
    }()

    /// Tells one version of the file from the next without opening it. An
    /// atomic write puts a new file in place of the old one, hence the inode.
    private struct Stamp: Equatable {
        var inode: UInt64
        var seconds: Int
        var nanoseconds: Int
        var size: Int64
    }

    private static func stamp() -> Stamp? {
        var s = stat()
        guard stat(file.path, &s) == 0 else { return nil }
        return Stamp(inode: UInt64(s.st_ino), seconds: s.st_mtimespec.tv_sec,
                     nanoseconds: s.st_mtimespec.tv_nsec, size: Int64(s.st_size))
    }

    /// What was read last, and the state of the file at that moment.
    private static var cached: (stamp: Stamp?, values: Values)?

    /// What 1.0.2 and earlier saved, for as long as there is no file yet.
    /// Where the system preferences do work, an upgrade should not turn the
    /// music back on.
    private static let legacy: Values = {
        var values = Values()
        if let old = ScreenSaverDefaults(forModuleWithName: module) {
            values.take { old.object(forKey: $0) }
        }
        return values
    }()

    /// The options sheet and the saver can be different processes, and the
    /// host process is kept between runs, so the file is looked at every
    /// time. That is one `stat`: the view asks on every frame while it is
    /// deciding about the music, and the file is read again only after it
    /// has changed.
    private static func current() -> Values {
        let now = stamp()
        if let c = cached, c.stamp == now { return c.values }
        var values = Values()
        if now == nil {
            values = legacy
        } else if let data = try? Data(contentsOf: file),
                  let saved = (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any] {
            values.take { saved[$0] }
        }
        cached = (now, values)
        return values
    }

    private static func save(_ values: Values) {
        // the sliders report every step of a drag, and the sheet sets
        // everything at once
        guard values != current() else { return }
        let saved: [String: Any] = [
            "music": values.music, "volume": values.volume, "hud": values.hud, "lowest": values.lowest,
            "fish": values.fish, "crab": values.crab, "outline": values.outline,
            "scene": values.scene, "tankFish": values.tankFish, "tankCrab": values.tankCrab,
            "tankOutline": values.tankOutline,
        ]
        if let data = try? PropertyListSerialization.data(fromPropertyList: saved, format: .xml, options: 0) {
            try? FileManager.default.createDirectory(
                at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try? data.write(to: file, options: .atomic)
        }
        // If the write failed, the choice still holds while this process lives.
        cached = (stamp(), values)
    }

    static var music: Bool {
        get { current().music }
        set { var v = current(); v.music = newValue; save(v) }
    }

    static var volume: Float {
        get { min(max(current().volume, 0), 1) }
        set { var v = current(); v.volume = newValue; save(v) }
    }

    static var hud: Bool {
        get { current().hud }
        set { var v = current(); v.hud = newValue; save(v) }
    }

    static var lowest: Float {
        get { min(max(current().lowest, 0), 1) }
        set { var v = current(); v.lowest = newValue; save(v) }
    }

    static var fish: Bool {
        get { current().fish }
        set { var v = current(); v.fish = newValue; save(v) }
    }

    static var crab: Bool {
        get { current().crab }
        set { var v = current(); v.crab = newValue; save(v) }
    }

    /// The crab's legs drawn with an outline and a filling, not as strokes:
    /// `outline` on the reef, `tankOutline` in the aquarium.
    static var outline: Bool {
        get { current().outline }
        set { var v = current(); v.outline = newValue; save(v) }
    }

    static var scene: SceneChoice {
        get { SceneChoice(rawValue: current().scene) ?? .random }
        set { var v = current(); v.scene = newValue.rawValue; save(v) }
    }

    static var tankFish: Bool {
        get { current().tankFish }
        set { var v = current(); v.tankFish = newValue; save(v) }
    }

    static var tankCrab: Bool {
        get { current().tankCrab }
        set { var v = current(); v.tankCrab = newValue; save(v) }
    }

    static var tankOutline: Bool {
        get { current().tankOutline }
        set { var v = current(); v.tankOutline = newValue; save(v) }
    }
}

/// The options sheet: built by hand, there is no nib in the bundle.
final class SettingsSheet: NSObject {
    let window: NSWindow
    private let content = NSView(frame: NSRect(x: 0, y: 0, width: 360, height: 520))
    private var panel: NSPanel?
    private var watch: Timer?
    private let musicBox = NSButton(checkboxWithTitle: "Play ambient music", target: nil, action: nil)
    private let hudBox = NSButton(checkboxWithTitle: "Show the status line", target: nil, action: nil)
    private let sceneMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let fishBox = NSButton(checkboxWithTitle: "Fish", target: nil, action: nil)
    private let crabBox = NSButton(checkboxWithTitle: "Crab", target: nil, action: nil)
    private let tankCrabBox = NSButton(checkboxWithTitle: "Crab", target: nil, action: nil)
    private let tankFishBox = NSButton(checkboxWithTitle: "Fish", target: nil, action: nil)
    private let legsMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let tankLegsMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let slider = NSSlider(value: 0.6, minValue: 0, maxValue: 1, target: nil, action: nil)
    private let lowestSlider = NSSlider(value: 0, minValue: 0, maxValue: 1, target: nil, action: nil)
    var onChange: (() -> Void)?

    override init() {
        window = NSWindow(
            contentRect: content.frame, styleMask: [.titled], backing: .buffered, defer: true)
        super.init()
        window.title = "ASCII Reef"
        window.isReleasedWhenClosed = false

        let title = NSTextField(labelWithString: "ASCII Reef")
        title.font = .boldSystemFont(ofSize: 14)
        let volumeLabel = NSTextField(labelWithString: "Volume")
        let sceneLabel = NSTextField(labelWithString: "Scene")
        let lowestLabel = NSTextField(labelWithString: "Fish's lowest level")
        let legsLabel = NSTextField(labelWithString: "Crab's legs")
        let tankLegsLabel = NSTextField(labelWithString: "Crab's legs")
        let done = NSButton(title: "Done", target: self, action: #selector(close))
        done.keyEquivalent = "\r"
        done.bezelStyle = .rounded

        for box in [musicBox, hudBox, fishBox, crabBox, tankCrabBox, tankFishBox] {
            box.target = self
            box.action = #selector(changed)
        }
        sceneMenu.addItems(withTitles: ["Reef", "Aquarium", "Aquarium v2", "Random"])
        sceneMenu.toolTip = "The reef with the anemone, the aquarium, the aquarium in characters alone (v2), or one of the three picked each time the screen saver starts."
        for menu in [legsMenu, tankLegsMenu] {
            menu.addItems(withTitles: ["Outlined", "Strokes"])
            menu.toolTip = "How the crab's legs are drawn: with an outline and a filling, like its claws, "
                + "or as strokes that run along them."
        }
        for menu in [sceneMenu, legsMenu, tankLegsMenu] {
            menu.target = self
            menu.action = #selector(changed)
        }
        for s in [slider, lowestSlider] {
            s.target = self
            s.action = #selector(changed)
            s.isContinuous = true
        }
        lowestSlider.numberOfTickMarks = 3
        lowestSlider.tickMarkPosition = .below
        lowestSlider.toolTip = "How far down the fish swims, as a share of its highest level: "
            + "0.0 lets it go all the way down, 1.0 keeps it at the top."

        func row(_ views: [NSView], spacing: CGFloat = 10) -> NSStackView {
            let r = NSStackView(views: views)
            r.orientation = .horizontal
            r.spacing = spacing
            return r
        }
        let volumeRow = row([volumeLabel, slider])
        let sceneRow = row([sceneLabel, sceneMenu])
        let legsRow = row([legsLabel, legsMenu])
        let tankLegsRow = row([tankLegsLabel, tankLegsMenu])
        let lowestRow = row([lowestLabel, lowestSlider])
        // what the three tick marks stand for, under the slider
        let marks = NSStackView(views: ["0.0", "0.5", "1.0"].map { text -> NSTextField in
            let mark = NSTextField(labelWithString: text)
            mark.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
            mark.textColor = .secondaryLabelColor
            return mark
        })
        marks.orientation = .horizontal
        marks.distribution = .equalSpacing
        let marksIndent = NSView()
        let marksRow = row([marksIndent, marks])
        let doneRow = row([NSView(), done])

        /// What belongs to one scene, under its name.
        func group(_ name: String, _ views: [NSView]) -> NSBox {
            let inner = NSStackView(views: views)
            inner.orientation = .vertical
            inner.alignment = .leading
            inner.spacing = 10
            inner.translatesAutoresizingMaskIntoConstraints = false
            let box = NSBox()
            box.title = name
            box.contentViewMargins = NSSize(width: 12, height: 10)
            box.contentView?.addSubview(inner)
            if let host = box.contentView {
                NSLayoutConstraint.activate([
                    inner.leadingAnchor.constraint(equalTo: host.leadingAnchor),
                    inner.trailingAnchor.constraint(equalTo: host.trailingAnchor),
                    inner.topAnchor.constraint(equalTo: host.topAnchor),
                    inner.bottomAnchor.constraint(equalTo: host.bottomAnchor),
                ])
            }
            return box
        }
        let reefBox = group("Reef", [fishBox, lowestRow, marksRow, crabBox, legsRow])
        let tankBox = group("Aquarium", [tankCrabBox, tankLegsRow, tankFishBox])
        (reefBox.contentView?.subviews.first as? NSStackView)?.setCustomSpacing(2, after: lowestRow)

        let stack = NSStackView(views: [title, musicBox, volumeRow, hudBox, sceneRow, reefBox, tankBox, doneRow])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 22, bottom: 18, right: 22)
        stack.translatesAutoresizingMaskIntoConstraints = false
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor),
            stack.topAnchor.constraint(equalTo: content.topAnchor),
            volumeRow.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
            reefBox.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
            tankBox.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
            doneRow.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
            lowestRow.widthAnchor.constraint(equalTo: reefBox.widthAnchor, constant: -30),
            marksRow.widthAnchor.constraint(equalTo: lowestRow.widthAnchor),
            marksIndent.widthAnchor.constraint(equalTo: lowestLabel.widthAnchor),
            // the labels in front of a control are one column
            volumeLabel.widthAnchor.constraint(equalTo: legsLabel.widthAnchor),
            sceneLabel.widthAnchor.constraint(equalTo: legsLabel.widthAnchor),
            tankLegsLabel.widthAnchor.constraint(equalTo: legsLabel.widthAnchor),
        ])
        // as tall as what is in it
        content.setFrameSize(NSSize(width: content.frame.width, height: stack.fittingSize.height))
        stack.bottomAnchor.constraint(equalTo: content.bottomAnchor).isActive = true
        window.setContentSize(content.frame.size)
        window.contentView = content
        load()
    }

    func load() {
        musicBox.state = Settings.music ? .on : .off
        hudBox.state = Settings.hud ? .on : .off
        slider.floatValue = Settings.volume
        lowestSlider.floatValue = Settings.lowest
        sceneMenu.selectItem(at: SceneChoice.allCases.firstIndex(of: Settings.scene) ?? 3)
        fishBox.state = Settings.fish ? .on : .off
        crabBox.state = Settings.crab ? .on : .off
        tankFishBox.state = Settings.tankFish ? .on : .off
        tankCrabBox.state = Settings.tankCrab ? .on : .off
        legsMenu.selectItem(at: Settings.outline ? 0 : 1)
        tankLegsMenu.selectItem(at: Settings.tankOutline ? 0 : 1)
        enable()
    }

    private func enable() {
        slider.isEnabled = Settings.music
        lowestSlider.isEnabled = Settings.fish
        legsMenu.isEnabled = Settings.crab
        tankLegsMenu.isEnabled = Settings.tankCrab
    }

    @objc private func changed() {
        Settings.music = musicBox.state == .on
        Settings.hud = hudBox.state == .on
        Settings.volume = slider.floatValue
        Settings.lowest = lowestSlider.floatValue
        Settings.scene = SceneChoice.allCases[max(sceneMenu.indexOfSelectedItem, 0)]
        Settings.fish = fishBox.state == .on
        Settings.crab = crabBox.state == .on
        Settings.tankFish = tankFishBox.state == .on
        Settings.tankCrab = tankCrabBox.state == .on
        Settings.outline = legsMenu.indexOfSelectedItem == 0
        Settings.tankOutline = tankLegsMenu.indexOfSelectedItem == 0
        enable()
        onChange?()
    }

    /// The window to hand to the host, which will begin it as a sheet.
    func prepare() -> NSWindow {
        closePanel()
        window.contentView = content
        load()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in self?.detachIfNotShown() }
        return window
    }

    /// macOS 26: once the Screen Saver sheet of System Settings has been
    /// opened a second time, a sheet the host begins never reaches the
    /// screen, and it blocks "Options…" for as long as it is not ended.
    private func detachIfNotShown() {
        guard let parent = window.sheetParent, !window.occlusionState.contains(.visible) else { return }
        settingsLog.notice("the options sheet was not shown: opening a panel instead")
        parent.endSheet(window)
        window.orderOut(nil)

        let p = NSPanel(contentRect: content.frame, styleMask: [.titled, .fullSizeContentView, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        p.title = window.title
        p.titleVisibility = .hidden
        p.titlebarAppearsTransparent = true
        p.isMovableByWindowBackground = true
        p.isReleasedWhenClosed = false
        p.isFloatingPanel = true
        p.level = .modalPanel
        p.hidesOnDeactivate = false
        p.contentView = content
        p.setFrameOrigin(SettingsSheet.origin(for: p.frame.size))
        // the main window of System Settings and its Screen Saver sheet
        let under = SettingsSheet.settingsWindows().map(\.id)
        p.orderFrontRegardless()
        panel = p
        // nothing tells the host that the sheet under the panel has been closed
        watch = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            let now = Set(SettingsSheet.settingsWindows().map(\.id))
            if !under.allSatisfy(now.contains) { self?.closePanel() }
        }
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

    /// Centred on the Screen Saver sheet of System Settings, or on the screen with the pointer.
    private static func origin(for size: NSSize) -> NSPoint {
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        let area = settingsWindows().first?.frame ?? screen?.visibleFrame ?? .zero
        return NSPoint(x: area.midX - size.width / 2, y: area.midY - size.height / 2)
    }

    func closePanel() {
        watch?.invalidate()
        watch = nil
        panel?.close()
        panel = nil
    }

    @objc private func close() {
        if panel != nil {
            closePanel()
        } else if let parent = window.sheetParent {
            parent.endSheet(window)
        } else {
            window.close()
        }
    }
}
