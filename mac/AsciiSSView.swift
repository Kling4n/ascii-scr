import AppKit
import OpenGL.GL3
import ScreenSaver

/// An OpenGL view that is drawn when it is told to display. Every view has a layer on recent
/// systems, and an OpenGL view with a layer shows only what is drawn in draw(_:).
final class GLView: NSOpenGLView {
    var render: (() -> Bool)?

    override func draw(_ dirtyRect: NSRect) {
        guard let context = openGLContext else { return }
        context.makeCurrentContext()
        if render?() != true {
            glClearColor(0, 0, 0, 1)
            glClear(GLbitfield(GL_COLOR_BUFFER_BIT))
        }
        context.flushBuffer()
    }
}

/// The screen saver: the engine draws into an OpenGL view, a frame each time the system asks
/// for one. How it lives in the system's host process is as in the original saver
/// (../Sources/AsciiReef/AsciiReefView.swift), which found those things out.
@objc(AsciiSSView)
public final class AsciiSSView: ScreenSaverView {
    private var gl: GLView?
    private var engine: UnsafeMutableRawPointer?
    private var engineIsThumbnail = false
    private var failed = false
    private var stopped = false
    private var dormant = false
    private var holdsMusic = false
    private var volume: Float = -1
    private var lastMusicCheck: CFTimeInterval = 0
    private var startedAt: CFTimeInterval = 0
    private var dismissedAt: CFTimeInterval?
    private var lastWatch: CFTimeInterval = 0
    private var options: OptionsPanel?
    private static let live = NSHashTable<AsciiSSView>.weakObjects()
    /// frames that made it to the screen (the test host reads this)
    @objc public private(set) dynamic var framesDrawn = 0

    public override init?(frame: NSRect, isPreview: Bool) {
        super.init(frame: frame, isPreview: isPreview)
        setUp()
    }

    public required init?(coder: NSCoder) {
        super.init(coder: coder)
        setUp()
    }

    deinit {
        DistributedNotificationCenter.default().removeObserver(self)
        if holdsMusic { Music.shared.release() }
        dropEngine()
        options?.close()
    }

    private func setUp() {
        animationTimeInterval = 1.0 / 30.0
        wantsLayer = true
        AsciiSSView.live.add(self)
        // the engine now rather than with the first frame, so that the log says at once if it will not load
        _ = Library.shared
        saverLog.info("view \(Int(self.bounds.width))x\(Int(self.bounds.height)) in \(ProcessInfo.processInfo.processName, privacy: .public)[\(getpid())]")

        guard let format = AsciiSSView.pixelFormat(),
              let view = GLView(frame: bounds, pixelFormat: format)
        else {
            saverLog.error("no OpenGL 4.1 pixel format, not even Apple's software renderer")
            return
        }
        view.wantsBestResolutionOpenGLSurface = true
        view.autoresizingMask = [.width, .height]
        view.render = { [weak self] in self?.render() ?? false }
        addSubview(view)
        gl = view

        // Since macOS 14 the host process is kept around after the saver is
        // dismissed and stopAnimation is not always called.
        DistributedNotificationCenter.default().addObserver(
            self, selector: #selector(saverWillStop),
            name: Notification.Name("com.apple.screensaver.willstop"), object: nil)
    }

    /// OpenGL 4.1 core on the graphics card, or else Apple's software renderer: a Mac without
    /// one that will do (a virtual one, or a login over ssh with nobody at the screen) still
    /// gets a picture, if a slow one. ASCIISS_SOFTWARE=1 asks for the software one only.
    private static func pixelFormat() -> NSOpenGLPixelFormat? {
        let common: [NSOpenGLPixelFormatAttribute] = [
            NSOpenGLPixelFormatAttribute(NSOpenGLPFAOpenGLProfile), NSOpenGLPixelFormatAttribute(NSOpenGLProfileVersion4_1Core),
            NSOpenGLPixelFormatAttribute(NSOpenGLPFADoubleBuffer),
            NSOpenGLPixelFormatAttribute(NSOpenGLPFAColorSize), 24,
            NSOpenGLPixelFormatAttribute(NSOpenGLPFAAlphaSize), 8,
        ]
        let gpu = common + [NSOpenGLPixelFormatAttribute(NSOpenGLPFAAccelerated)]
        // kCGLRendererGenericFloatID
        let software = common + [NSOpenGLPixelFormatAttribute(NSOpenGLPFARendererID), 0x0002_0400]
        let onlySoftware = ProcessInfo.processInfo.environment["ASCIISS_SOFTWARE"] == "1"
        let tries = onlySoftware ? [("software", software)] : [("graphics card", gpu), ("software", software)]
        for (name, attributes) in tries {
            if let format = NSOpenGLPixelFormat(attributes: attributes + [0]) {
                if name == "software" { saverLog.notice("drawing with Apple's software renderer") }
                return format
            }
            saverLog.info("no OpenGL 4.1 pixel format on the \(name, privacy: .public)")
        }
        return nil
    }

    /// The little picture in System Settings, as opposed to the real thing.
    /// Judged by size: `isPreview` is not reliable on recent systems.
    private var isThumbnail: Bool {
        bounds.width < 520 || bounds.height < 340
    }

    /// Whether this is the screen saver itself and not the full-size copy System Settings
    /// keeps out of sight during a preview: who is in front tells.
    private var isRealScreenSaver: Bool {
        guard ProcessInfo.processInfo.processName == "legacyScreenSaver" else { return true }
        if AsciiSSView.isRunning("com.apple.ScreenSaver.Engine") { return true }
        return NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.loginwindow"
    }

    private static func isRunning(_ bundleID: String) -> Bool {
        !NSRunningApplication.runningApplications(withBundleIdentifier: bundleID).isEmpty
    }

    private static var screenIsLocked: Bool {
        (CGSessionCopyCurrentDictionary() as? [String: Any])?["CGSSessionScreenIsLocked"] as? Bool ?? false
    }

    private var mayBeSeen: Bool {
        isRealScreenSaver || AsciiSSView.screenIsLocked
            || NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.systempreferences"
    }

    public override func startAnimation() {
        super.startAnimation()
        stopped = false
        dormant = false
        dismissedAt = nil
        startedAt = CACurrentMediaTime()
        saverLog.info("start \(Int(self.bounds.width))x\(Int(self.bounds.height))")
    }

    public override func stopAnimation() {
        super.stopAnimation()
        saverLog.info("stop \(Int(self.bounds.width))x\(Int(self.bounds.height))")
        options?.close()
        releaseMusic()
        dropEngine()
    }

    @objc private func saverWillStop(_ note: Notification) {
        guard !isThumbnail else { return }
        saverLog.info("willstop: leaving")
        stopped = true
        holdsMusic = false
        Music.shared.stopAll(fade: 0.25)
        if #available(macOS 14.0, *) {
            // nothing will ask us to go away; without this the process (and the music)
            // would live on behind the desktop
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { exit(0) }
        }
    }

    public override func draw(_ rect: NSRect) {
        NSColor.black.setFill()
        rect.fill()
    }

    public override func animateOneFrame() {
        guard !stopped else { return }
        watchForDismissal()
        guard !dormant, let view = gl else { return }
        view.display()
        followMusic()
    }

    /// Called by the OpenGL view with its context current.
    private func render() -> Bool {
        guard let lib = Library.shared, !failed, let view = gl else { return false }
        // the view gets its real size a moment after it starts
        if engine != nil && engineIsThumbnail != isThumbnail { dropEngine() }
        if engine == nil {
            engineIsThumbnail = isThumbnail
            engine = lib.create(thumbnail: engineIsThumbnail)
            guard let e = engine else {
                failed = true
                saverLog.error("the engine would not draw here; see AsciiSS.log")
                return false
            }
            animationTimeInterval = 1.0 / Double(max(lib.fps(e), 10))
        }
        guard let e = engine else { return false }
        let pixels = view.convertToBacking(view.bounds).size
        guard lib.draw(e, width: Int(pixels.width), height: Int(pixels.height)) else { return false }
        framesDrawn += 1
        return true
    }

    private func dropEngine() {
        guard let e = engine else { return }
        engine = nil
        gl?.openGLContext?.makeCurrentContext()
        Library.shared?.destroy(e)
    }

    /// The engine says when the reef wants its music; this plays it, on the real screen saver only.
    private func followMusic() {
        guard let lib = Library.shared else { return }
        let want = lib.music
        if want < 0 {
            releaseMusic()
            return
        }
        if holdsMusic {
            if want != volume {
                volume = want
                Music.shared.setVolume(want)
            }
            return
        }
        let now = CACurrentMediaTime()
        guard !isThumbnail, now - lastMusicCheck >= 1 else { return }
        lastMusicCheck = now
        guard isRealScreenSaver else { return }
        holdsMusic = true
        volume = want
        Music.shared.acquire(volume: want)
    }

    private func releaseMusic() {
        guard holdsMusic else { return }
        holdsMusic = false
        Music.shared.release()
    }

    /// The host can outlive the saver and keep asking for frames (the original saver saw 20 hours).
    private func watchForDismissal() {
        let now = CACurrentMediaTime()
        guard !isThumbnail, now - lastWatch >= 1 else { return }
        lastWatch = now
        if mayBeSeen {
            dormant = false
            dismissedAt = nil
            return
        }
        if dormant {
            leaveIfNothingToShow()
            return
        }
        let sinceStart = now - startedAt
        let sinceInput = CGEventSource.secondsSinceLastEventType(
            .combinedSessionState, eventType: CGEventType(rawValue: ~0)!)
        if dismissedAt == nil, sinceStart > 3, sinceInput < sinceStart - 2 {
            dismissedAt = now - sinceInput
            saverLog.info("input \(Int(sinceInput)) s ago, \(Int(sinceStart)) s after the start: dismissed")
        }
        if let at = dismissedAt, now - at > 60 { goDormant() }
    }

    private func goDormant() {
        dormant = true
        releaseMusic()
        dropEngine()
        saverLog.notice("dormant")
        leaveIfNothingToShow()
    }

    private func leaveIfNothingToShow() {
        guard ProcessInfo.processInfo.processName == "legacyScreenSaver",
              AsciiSSView.live.allObjects.allSatisfy({ $0.dormant }),
              !AsciiSSView.isRunning("com.apple.systempreferences") else { return }
        saverLog.notice("nothing left to show: leaving")
        exit(0)
    }

    /// The settings were changed: every screen reads them again.
    private func reload() {
        guard let e = engine else { return }
        Library.shared?.reload(e)
    }

    // MARK: options

    public override var hasConfigureSheet: Bool { Library.shared != nil }

    public override var configureSheet: NSWindow? {
        let o = options ?? OptionsPanel()
        options = o
        o.onChange = {
            for view in AsciiSSView.live.allObjects { view.reload() }
        }
        return o.prepare()
    }
}
