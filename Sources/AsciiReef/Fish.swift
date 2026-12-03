import Foundation
import simd

struct SwimBounds {
    var halfW: Float  // half the width of the view at the anemone's depth
    var top: Float    // height of the top edge of the view there
    var eye: V3       // where the camera is
    var yLo: Float
    var zLo: Float
    var zHi: Float
    var home: Float   // half width of the anemone

    /// Pull a point back to where the whole fish is still in view: the
    /// nearer it comes, the less room there is.
    func fit(_ p: V3) -> V3 {
        let k = max(eye.z - p.z, 1) / eye.z
        let xr = max(halfW * k - 0.9, 0.3)
        let yHi = max(eye.y + (top - eye.y) * k - 0.66, yLo + 0.2)
        return V3(min(max(p.x, -xr), xr), min(max(p.y, yLo), yHi), p.z)
    }
}

/// A clownfish: a bending body of revolution plus fins made of single rays.
final class Fish {
    static let orange = rgb(255, 126, 26)
    static let deep = rgb(230, 72, 20)
    static let face = rgb(255, 172, 62)
    static let white = rgb(250, 248, 240)
    static let dark = rgb(104, 80, 148)
    static let rimTint = rgb(208, 224, 255)
    static let eyeTint = rgb(255, 236, 170)
    static let ramp: [UInt8] = Array("-=+#@&%8BQ$".utf8)
    static let oid: UInt16 = 1
    /// body length in world units
    static let L: Float = 1.2

    // half height of the body along its length (0 = nose, 1 = root of the tail)
    private static let profS: [Float] = [0, 0.02, 0.06, 0.12, 0.20, 0.30, 0.42, 0.55, 0.68, 0.80, 0.90, 1.0]
    private static let profH: [Float] = [0, 0.058, 0.106, 0.152, 0.196, 0.232, 0.248, 0.236, 0.194, 0.132, 0.086, 0.070]
    static let eyeAt = V3(0.5 - 0.105, 0.045, 0)
    static let eyeR: Float = 0.036

    static func halfHeight(_ s: Float) -> Float {
        if s <= 0 { return 0 }
        if s >= 1 { return profH[profH.count - 1] }
        var i = 1
        while profS[i] < s { i += 1 }
        let t = (s - profS[i - 1]) / (profS[i] - profS[i - 1])
        return lerp(profH[i - 1], profH[i], t)
    }

    static func halfWidth(_ s: Float) -> Float { halfHeight(s) * (0.5 - 0.2 * min(s, 1)) }

    /// Colour of the skin at a point of the unbent body; `eye` is 1 on the
    /// iris and 2 on the pupil.
    static func skin(_ lp: V3) -> (color: V3, eye: Int) {
        let s = 0.5 - lp.x
        let h = max(halfHeight(s), 1e-3)
        let v = clampf(lp.y / h, -1, 1)

        let ex = lp.x - eyeAt.x, ey = lp.y - eyeAt.y
        let ed = (ex * ex + ey * ey).squareRoot()
        if ed < eyeR * 0.45 { return (eyeTint, 2) }
        if ed < eyeR { return (eyeTint, 1) }

        // three white bars, each edged in dark
        let d1 = abs(s - (0.222 - 0.030 * v)) - 0.046
        let d2 = abs(s - (0.535 - 0.045 * (1 - v * v))) - (0.058 + 0.012 * v)
        let d3 = abs(s - 0.885) - 0.030
        let d = min(d1, min(d2, d3))
        if d < 0 { return (white, 0) }
        if d < 0.011 { return (dark, 3) }

        var c = lerp(deep, orange, smooth(-0.9, 0.5, v))
        c = lerp(c, face, smooth(0.17, 0.02, s) * 0.8)
        return (c, 0)
    }

    static func finColor(_ q: Float) -> V3 {
        if q < 0.5 { return lerp(deep, orange, q * 2) }
        if q < 0.62 { return lerp(orange, dark, (q - 0.5) / 0.12) }
        if q < 0.84 { return dark }
        return rimTint
    }

    // state
    var pos = V3(0.9, 1.35, 0.35)
    var vel = V3.zero
    var yaw: Float = .pi
    var pitch: Float = 0
    var roll: Float = 0
    var yawRate: Float = 0
    var bend: Float = 0
    var speed: Float = 0.25
    var effort: Float = 0.4
    var hz: Float = 1.2
    var phase: Float = 0
    var pect: Float = 0
    var F = V3(-1, 0, 0), U = V3(0, 1, 0), S = V3(0, 0, -1)

    private var target = V3(-0.8, 1.2, 0.3)
    private var wantsRest = false
    private var resting = false
    private var restLeft: Float = 0
    private var legEffort: Float = 0.6
    private var legTime: Float = 0

    private func pickTarget(_ rng: inout RNG, _ b: SwimBounds) {
        var best = target
        var rest = false
        for _ in 0..<14 {
            let r = rng.uni()
            var t: V3
            var isRest = false
            if r < 0.2 {
                // a quiet place among the arms
                t = V3(rng.range(-0.6, 0.6) * b.home, rng.range(1.05, 1.35), rng.range(0.35, 0.85))
                isRest = true
            } else if r < 0.68 {
                // around and above the anemone
                t = V3(rng.range(-1.2, 1.2) * b.home, rng.range(1.1, 1.9), rng.range(0.0, 1.05))
            } else {
                // out into open water
                t = V3(rng.range(-b.halfW, b.halfW), rng.range(b.yLo + 0.35, b.top), rng.range(b.zLo, b.zHi))
            }
            t = b.fit(t)
            best = t
            rest = isRest
            let d = t - pos
            let hl = (d.x * d.x + d.z * d.z).squareRoot()
            if simd_length(d) > 0.8 && abs(d.x) > 0.6 * hl { break }
        }
        target = best
        wantsRest = rest
        resting = false
        legTime = 0
        legEffort = rest ? rng.range(0.35, 0.5) : rng.range(0.42, 0.85)
        restLeft = rng.range(3.5, 9)
    }

    func update(dt: Float, t: Float, rng: inout RNG, bounds b: SwimBounds) {
        legTime += dt
        var to = target - pos
        var dist = simd_length(to)

        if resting {
            restLeft -= dt
            if restLeft <= 0 { pickTarget(&rng, b) }
        } else if wantsRest {
            if dist < 0.26 { resting = true } else if legTime > 24 { pickTarget(&rng, b) }
        } else if dist < 0.34 || legTime > 22 {
            pickTarget(&rng, b)
        }
        to = target - pos
        dist = simd_length(to)

        let hl = max((to.x * to.x + to.z * to.z).squareRoot(), 1e-4)
        var wantYaw = atan2(to.z, to.x)
        var wantPitch = clampf(atan2(to.y, hl), -0.42, 0.42) * 0.7
        var wantEffort = clampf(0.3 + dist * 0.22, 0.3, legEffort)
        if resting {
            // hang side-on, looking around a little
            let look = 0.3 * sin(t * 0.23) + 0.12 * sin(t * 0.61)
            wantYaw = cos(yaw) >= 0 ? look : .pi + look
            wantPitch = 0.07 * sin(t * 0.47)
            wantEffort = 0.05
        }

        let dyaw = wrapAngle(wantYaw - yaw)
        let maxTurn: Float = resting ? 0.45 : 0.7 + 1.3 * effort + (dist < 0.9 ? 0.9 : 0)
        let wantRate = clampf(dyaw * 1.8, -maxTurn, maxTurn)
        yawRate += (wantRate - yawRate) * min(1, dt * 3)
        yaw = wrapAngle(yaw + yawRate * dt)
        pitch += (wantPitch - pitch) * min(1, dt * 1.3)
        roll += (clampf(yawRate * 0.2, -0.28, 0.28) - roll) * min(1, dt * 2)
        bend += (yawRate - bend) * min(1, dt * 4)
        effort += (wantEffort - effort) * min(1, dt * 1.4)

        hz = 0.75 + 1.5 * effort
        phase += TAU * hz * dt
        if phase > 1000 * TAU { phase -= 1000 * TAU }
        pect += TAU * (0.8 + 0.6 * (1 - effort)) * dt
        if pect > 1000 * TAU { pect -= 1000 * TAU }

        // every sweep of the tail gives a push, twice per beat
        var want: Float = resting ? 0 : (0.12 + 0.8 * effort) * (1 - 0.55 * min(1, abs(dyaw) / 2.2))
        want *= 1 + 0.22 * sin(2 * phase)
        speed += (want - speed) * min(1, dt * 1.3)

        let cp = cos(pitch)
        F = V3(cp * cos(yaw), sin(pitch), cp * sin(yaw))
        let s0 = norm(simd_cross(F, V3(0, 1, 0)), V3(0, 0, 1))
        let u0 = simd_cross(s0, F)
        U = u0 * cos(roll) + s0 * sin(roll)
        S = s0 * cos(roll) - u0 * sin(roll)

        vel = F * speed
        pos += vel * dt
        if resting {
            pos += (target - pos) * min(1, dt * 0.2)
            pos.y += 0.03 * sin(t * 0.9) * dt
        }
        pos.y = max(pos.y, b.yLo - 0.15)
    }

    /// Sideways displacement of the spine: the swimming wave plus the curl
    /// of a turn.
    @inline(__always) private func lateral(_ s: Float) -> Float {
        let amp = 0.04 + 0.075 * effort
        let env = 0.08 + 0.92 * pow(max(s, 0), 1.8)
        let c = s - 0.4
        return amp * env * sin(phase - TAU * 0.85 * s) + bend * 0.2 * c * c
    }

    @inline(__always) private func world(_ lx: Float, _ ly: Float, _ lz: Float) -> V3 {
        pos + (F * lx + U * ly + S * lz) * Fish.L
    }

    /// Is a world point inside the body? Returns where to push it to if so.
    func pushOut(_ p: V3, margin: Float) -> V3? {
        let d = p - pos
        let lx = simd_dot(d, F), ly = simd_dot(d, U), lz = simd_dot(d, S)
        let a = 0.54 * Fish.L + margin, b = 0.28 * Fish.L + margin, c = 0.13 * Fish.L + margin
        let q = (lx * lx) / (a * a) + (ly * ly) / (b * b) + (lz * lz) / (c * c)
        if q >= 1 || q < 1e-6 { return nil }
        let k = 1 / q.squareRoot()
        return pos + F * (lx * k) + U * (ly * k) + S * (lz * k)
    }

    // MARK: drawing

    private func ray(_ buf: CellBuffer, _ cam: Camera, _ a: V3, _ m: V3, _ b: V3, _ bright: Float) {
        let n = 7
        var prev = cam.project(a)
        for k in 1...n {
            let q = Float(k) / Float(n)
            let ab = lerp(a, m, q), mb = lerp(m, b, q)
            let cur = cam.project(lerp(ab, mb, q))
            let col = Fish.finColor(q - 0.5 / Float(n)) * (bright * (0.45 + 0.55 * fog(cur.z)))
            buf.stroke(prev, cur, col)
            prev = cur
        }
    }

    private func ray(_ buf: CellBuffer, _ cam: Camera, _ a: V3, _ b: V3, _ bright: Float) {
        ray(buf, cam, a, (a + b) * 0.5, b, bright)
    }

    func draw(_ buf: CellBuffer, _ cam: Camera, time: Float) {
        // body
        let NS = 28, NT = 14
        var P = [V3](repeating: .zero, count: NS * NT)
        var LP = [V3](repeating: .zero, count: NS * NT)
        var C = [V3](repeating: .zero, count: NS)
        for i in 0..<NS {
            let s = pow(Float(i) / Float(NS - 1), 1.25)
            let h = Fish.halfHeight(s), w = Fish.halfWidth(s)
            let lat = lateral(s)
            C[i] = world(0.5 - s, 0, lat)
            for j in 0..<NT {
                let a = Float(j) / Float(NT) * TAU
                let ly = h * sin(a), lz = w * cos(a)
                LP[i * NT + j] = V3(0.5 - s, ly, lz)
                P[i * NT + j] = world(0.5 - s, ly, lz + lat)
            }
        }
        var V = [Vtx](repeating: Vtx(s: .zero, lum: 0, p: .zero), count: NS * NT)
        for i in 0..<NS {
            let ia = max(i - 1, 0), ib = min(i + 1, NS - 1)
            for j in 0..<NT {
                let k = i * NT + j
                let ja = (j + NT - 1) % NT, jb = (j + 1) % NT
                let ds = P[ib * NT + j] - P[ia * NT + j]
                let da = P[i * NT + jb] - P[i * NT + ja]
                var n = norm(simd_cross(da, ds), F)
                if simd_dot(n, P[k] - C[i]) < 0 { n = -n }
                if i == 0 { n = F }
                let toCam = norm(cam.pos - P[k])
                let diff = max(0, simd_dot(n, lightDir))
                let head = max(0, simd_dot(n, toCam))
                var l = 0.2 + 0.6 * diff + 0.3 * head * head
                // light rippling down from the surface
                l *= 0.82 + 0.36 * vnoise(P[k].x * 3.1 + time * 0.9, P[k].y * 2.2 + P[k].z * 3.1 - time * 0.6)
                let sp = cam.project(P[k])
                V[k] = Vtx(s: sp, lum: min(l, 1) * (0.45 + 0.55 * fog(sp.z)), p: LP[k])
            }
        }
        for i in 0..<(NS - 1) {
            for j in 0..<NT {
                let jb = (j + 1) % NT
                let a = V[i * NT + j], b = V[(i + 1) * NT + j]
                let c = V[i * NT + jb], d = V[(i + 1) * NT + jb]
                buf.tri(a, b, c, mat: Mat.body, oid: Fish.oid)
                buf.tri(c, b, d, mat: Mat.body, oid: Fish.oid)
            }
        }

        // eyes: one sure mark each, the near one wins the depth test
        for side in [Float(-1), 1] {
            let s = 0.5 - Fish.eyeAt.x
            let w = Fish.halfWidth(s)
            let hh = Fish.halfHeight(s)
            let y = Fish.eyeAt.y
            let z = w * (1 - (y * y) / (hh * hh)).squareRoot() * side
            var sp = cam.project(world(Fish.eyeAt.x, y, z + lateral(s)) + S * (side * 0.004))
            sp.z -= 0.012
            buf.plot(sp, ch("@"), Fish.eyeTint)
        }

        let lit: Float = 0.95

        // A fin gets about one ray per column it covers, so it reads as a
        // row of strokes at any distance.
        func rays(_ s0: Float, _ s1: Float, _ y: Float) -> Int {
            let a = cam.project(world(0.5 - s0, y, lateral(s0)))
            let b = cam.project(world(0.5 - s1, y, lateral(s1)))
            let d = max(abs(b.x - a.x), abs(b.y - a.y) * 1.5)
            return min(max(Int(d * 0.92) + 1, 5), 72)
        }

        // dorsal fin: two lobes with a notch between them
        let nd = rays(0.24, 0.81, 0.2)
        for i in 0..<nd {
            let u = Float(i) / Float(nd - 1)
            let s = 0.24 + 0.57 * u
            let l1: Float = u < 0.52 ? pow(sin(.pi * u / 0.52), 0.55) * 0.12 : 0
            let l2: Float = u > 0.42 ? pow(sin(.pi * (u - 0.42) / 0.58), 0.6) * 0.15 : 0
            let h = max(max(l1, l2), 0.03)
            let lean = 0.03 + 0.2 * u * u
            let y0 = Fish.halfHeight(s) * 0.9
            let st = s + h * lean
            let flutter = 0.012 * sin(phase * 1.3 - 9 * u)
            let a = world(0.5 - s, y0, lateral(s))
            let b = world(0.5 - st, y0 + h, lateral(st + 0.04) + flutter)
            ray(buf, cam, a, b, lit)
        }

        // anal fin
        let na = rays(0.60, 0.83, -0.15)
        for i in 0..<na {
            let u = Float(i) / Float(na - 1)
            let s = 0.60 + 0.23 * u
            let h = 0.03 + 0.1 * pow(sin(.pi * u), 0.6)
            let y0 = -Fish.halfHeight(s) * 0.9
            let st = s + h * 0.45
            let a = world(0.5 - s, y0, lateral(s))
            let b = world(0.5 - st, y0 - h, lateral(st + 0.04))
            ray(buf, cam, a, b, lit * 0.8)
        }

        for side in [Float(-1), 1] {
            // pelvic fins
            let ps: Float = 0.37
            let pb = V3(0.5 - ps, -Fish.halfHeight(ps) * 0.88, side * Fish.halfWidth(ps) * 0.45)
            for k in 0..<6 {
                let u = Float(k) / 5
                let ang = 0.3 + 0.75 * u
                let len = 0.15 * (1 - 0.35 * abs(u - 0.45) * 2)
                let tip = pb + V3(-sin(ang), -cos(ang), side * 0.28) * len
                let a = world(pb.x, pb.y, pb.z + lateral(ps))
                let b = world(tip.x, tip.y, tip.z + lateral(0.5 - tip.x))
                ray(buf, cam, a, b, lit * 0.8)
            }

            // pectoral fins beat like oars
            let qs: Float = 0.31
            let hinge = V3(0.5 - qs, -0.22 * Fish.halfHeight(qs), side * Fish.halfWidth(qs) * 0.9)
            let beat = pect + (side > 0 ? 0 : 2.2)
            let open = 0.62 + 0.36 * sin(beat) - 0.25 * effort
            let back = norm(V3(-1, -0.18, 0))
            let out = norm(V3(0, -0.25, side))
            let axis = back * cos(open) + out * sin(open)
            let upv = norm(V3(0.2, 1, 0))
            for k in 0..<10 {
                let a = Float(k) / 9 * 2 - 1
                let phi = 0.8 * a + 0.22 * sin(beat - 1.3 * a)
                let len = 0.2 * (1 - 0.3 * a * a)
                let dir = axis * cos(phi) + upv * sin(phi)
                let tip = hinge + dir * len
                let lat = lateral(qs)
                let p0 = world(hinge.x, hinge.y, hinge.z + lat)
                let p1 = world(tip.x, tip.y, tip.z + lat)
                ray(buf, cam, p0, p1, lit)
            }
        }

        // tail fin: a rounded fan that trails the wave of the body
        let nc = 21
        for k in 0..<nc {
            let a = Float(k) / Float(nc - 1) * 2 - 1
            let phi = 0.82 * a
            let len = 0.23 * (1 - 0.12 * a * a)
            let y0 = Fish.halfHeight(1) * 0.9 * a
            let dx = len * cos(phi), dy = len * sin(phi)
            let p0 = world(-0.48, y0, lateral(0.98))
            let pm = world(-0.48 - dx * 0.5, y0 + dy * 0.5, lateral(0.98 + dx * 0.5 + 0.03))
            let p1 = world(-0.48 - dx, y0 + dy, lateral(0.98 + dx + 0.08))
            ray(buf, cam, p0, pm, p1, lit)
        }
    }
}
