import AppKit

/// What "Options…" opens: the settings most often changed, and the way to the settings file
/// for the rest. It is a panel of its own, as in the original saver (Stage in
/// ../Sources/AsciiReef/Stage.swift): on macOS 26 a sheet the host begins is not shown
/// reliably, so the host gets an invisible one, which is ended at once.
final class OptionsPanel: NSObject, NSWindowDelegate {
    private let sheet = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1, height: 1), styleMask: [.titled],
                                 backing: .buffered, defer: true)
    private let panel: NSPanel
    private var asked = 0
    private var watch: Timer?
    /// The windows of System Settings when "Options…" was pressed.
    private var under: [Int] = []
    var onChange: (() -> Void)?

    override init() {
        // the host process is not the active application, and must not become it
        panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 480, height: 380),
                        styleMask: [.titled, .closable, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.title = "ASCII Screen Saver"
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        super.init()
        panel.delegate = self
        sheet.isReleasedWhenClosed = false
        sheet.alphaValue = 0
        sheet.hasShadow = false
        sheet.ignoresMouseEvents = true
    }

    /// The window to hand to the host; the options open once the host is done with it.
    func prepare() -> NSWindow {
        asked += 1
        if !panel.isVisible { under = OptionsPanel.settingsWindows() }
        endSheet(tries: 12, asked: asked)
        return sheet
    }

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
        let content = build()
        panel.contentView = content
        // as tall as what is in it
        panel.setContentSize(NSSize(width: 480, height: content.fittingSize.height))
        if !panel.isVisible {
            panel.center()
            // nothing tells the saver that System Settings has been closed
            let ids = under
            watch?.invalidate()
            watch = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
                let now = Set(OptionsPanel.settingsWindows())
                if !ids.allSatisfy(now.contains) { self?.close() }
            }
        }
        panel.orderFrontRegardless()
        panel.makeKey()
    }

    func close() {
        panel.close()
    }

    func windowWillClose(_ notification: Notification) {
        watch?.invalidate()
        watch = nil
    }

    private static func settingsWindows() -> [Int] {
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        let pids = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.systempreferences")
            .map { Int($0.processIdentifier) }
        return all.compactMap { w in
            guard let pid = w[kCGWindowOwnerPID as String] as? Int, pids.contains(pid),
                  (w[kCGWindowLayer as String] as? Int) == 0 else { return nil }
            return w[kCGWindowNumber as String] as? Int
        }
    }

    // MARK: the controls

    private func build() -> NSView {
        guard let lib = Library.shared else { return NSView() }

        let grid = NSGridView(views: [
            [label("Animation:"), popup("general.animation", lib.lines("choices:general.animation"), lib.get("general.animation"))],
            [label("Picture tube:"), popup("profile", [(key: "", label: "As it is")] + lib.lines("profiles"), "")],
            [label("Shader:"), popup("shadertoy.shader", lib.lines("shaders"), lib.get("shadertoy.shader"))],
        ])
        grid.column(at: 0).xPlacement = .trailing
        grid.rowAlignment = .firstBaseline
        grid.rowSpacing = 10
        grid.columnSpacing = 8
        // its own size: the stack would stretch it, and the grid gives the room to its first row and column
        let natural = grid.fittingSize
        grid.widthAnchor.constraint(equalToConstant: natural.width).isActive = true
        grid.heightAnchor.constraint(equalToConstant: natural.height).isActive = true

        let note = NSTextField(wrappingLabelWithString:
            "The picture tube's effects, the font and everything else are in the settings file. "
            + "There you can also save profiles of your own, as [profiles/Name].")
        note.textColor = .secondaryLabelColor
        note.preferredMaxLayoutWidth = 420

        let file = NSButton(title: "Show the Settings File", target: self, action: #selector(showFile))
        let done = NSButton(title: "Done", target: self, action: #selector(finish))
        done.keyEquivalent = "\r"
        let spacer = NSView()
        spacer.setContentHuggingPriority(.defaultLow, for: .horizontal)
        let buttons = NSStackView(views: [file, spacer, done])
        buttons.orientation = .horizontal

        let stack = NSStackView(views: [
            grid,
            check("shadertoy.rotate", "Show all shaders in turn", lib),
            check("reef.music", "Music with the reef", lib),
            check("reef.hud", "Status line on the reef", lib),
            note,
            buttons,
        ])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 20, right: 20)
        stack.setCustomSpacing(20, after: grid)
        stack.setCustomSpacing(20, after: note)
        buttons.translatesAutoresizingMaskIntoConstraints = false
        buttons.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -40).isActive = true
        return stack
    }

    private func label(_ text: String) -> NSTextField {
        NSTextField(labelWithString: text)
    }

    private func popup(_ key: String, _ items: [(key: String, label: String)], _ selected: String?) -> NSPopUpButton {
        let p = NSPopUpButton(frame: .zero, pullsDown: false)
        for item in items {
            p.addItem(withTitle: item.label)
            p.lastItem?.representedObject = item.key
            if item.key == selected { p.select(p.lastItem) }
        }
        p.identifier = NSUserInterfaceItemIdentifier(key)
        p.target = self
        p.action = #selector(picked(_:))
        return p
    }

    private func check(_ key: String, _ title: String, _ lib: Library) -> NSButton {
        let b = NSButton(checkboxWithTitle: title, target: self, action: #selector(toggled(_:)))
        b.identifier = NSUserInterfaceItemIdentifier(key)
        b.state = lib.get(key) == "1" ? .on : .off
        return b
    }

    @objc private func picked(_ sender: NSPopUpButton) {
        guard let key = sender.identifier?.rawValue,
              let value = sender.selectedItem?.representedObject as? String, !value.isEmpty else { return }
        if Library.shared?.set(key, value) == true { onChange?() }
    }

    @objc private func toggled(_ sender: NSButton) {
        guard let key = sender.identifier?.rawValue else { return }
        if Library.shared?.set(key, sender.state == .on ? "1" : "0") == true { onChange?() }
    }

    @objc private func showFile() {
        guard let path = Library.shared?.get("file"), !path.isEmpty else { return }
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }

    @objc private func finish() {
        close()
    }
}
