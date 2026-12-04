import Foundation
import simd

/// Something that pushes the arms of the anemone aside as it moves.
protocol Mover: AnyObject {
    var pos: V3 { get }
    var vel: V3 { get }
    func pushOut(_ p: V3, margin: Float) -> V3?
}

extension Fish: Mover {}

/// Where the crab walks: the sand around the anemone, mostly behind it, and the crown its arms grow from.
struct CrabGround {
    var seabed: Seabed
    var halfW: Float
    var eye: V3
    var zBack: Float
    var zFront: Float
    var home: Float
    var homeZ: Float
    /// the feet of the sea fans
    var posts: [V3] = []
    /// set to keep the crab to a small patch around this place, for looking at it
    var stage: V3?

    func spread(_ x: Float, _ z: Float) -> Float { seabed.spread(x, z) }
    func height(_ x: Float, _ z: Float) -> Float { seabed.height(x, z) }

    /// How far to either side the whole crab is still in view at this depth.
    func reach(_ z: Float) -> Float {
        max(halfW * (eye.z - z) / eye.z - 0.42, 0.3)
    }
}

/// A Sally Lightfoot crab: a flat shell on eight stepping legs and two claws it feeds with.
/// Local coordinates are (forward, up, side) in shell widths.
final class Crab: Mover {
    static let W: Float = 0.28
    static let shellOid: UInt16 = 2
    static let eyeOid: UInt16 = 3
    static let limbOid: UInt16 = 10
    static let ramp: [UInt8] = Array(":=+x#%@".utf8)

    static let red = rgb(236, 62, 46)
    static let deep = rgb(150, 34, 48)
    static let orange = rgb(255, 136, 44)
    static let yellow = rgb(255, 218, 124)
    static let face = rgb(168, 204, 242)
    static let pale = rgb(255, 228, 216)
    static let eyeTint = rgb(255, 240, 190)
    static let pupil = rgb(74, 64, 124)

    private static let stance: Float = 0.33
    private static let upperLeg: Float = 0.50
    private static let lowerLeg: Float = 0.80
    private static let upperArm: Float = 0.30
    private static let forearm: Float = 0.32
    private static let shoulder = V3(0.38, -0.12, 0.40)
    private static let carry = V3(0.60, -0.10, 0.46)
    private static let carryAim = V3(0.25, -0.05, -1)

    private struct Leg {
        let side: Float
        let group: Int
        let hip: V3
        let rest: V3
        let stride: Float
        let length: Float
        /// how far its knee leans forward, and how strongly it is bowed
        let lean: Float
        let bow: Float
        var foot = V3.zero
        var from = V3.zero
        var nudge = V3.zero
        var swing: Float = 1
    }

    private struct Bone {
        var a: V3
        var b: V3
        var r: Float
    }

    private struct Claw {
        let side: Float
        var hand: V3
        var aim: V3
        var open: Float = 0.45
        var clock: Float
        var spot = V3.zero
    }

    /// Legs drawn with an outline and a filling, like the claws, not as strokes.
    var outlinedLegs = false
    /// Never quite still: it shifts its weight and lifts a foot now and then.
    var lively = false

    private(set) var pos: V3
    private(set) var vel = V3.zero
    private(set) var F = V3(0, 0, 1), U = V3(0, 1, 0), S = V3(-1, 0, 0)
    private(set) var yaw: Float = .pi / 2
    private var yawRate: Float = 0
    private var speed: Float = 0
    private var slope = V3(0, 1, 0)
    private var legs: [Leg] = []
    private var claws: [Claw] = []
    private var bones: [Bone] = []
    private var blink: [Float] = [0, 0]
    private var nextBlink: Float = 6

    private var target: V3
    private var walking = false
    private var foraging = true
    private var inAnemone = false
    private var busyLeft: Float = 6
    private var legTime: Float = 0
    private var pace: Float = 0.3
    private var burstLeft: Float = 1.5
    private var pauseLeft: Float = 0
    private var detour: Float = 0
    private var dart: Float = 0
    private var dartLeft: Float = 0
    private var swingTime: Float = 0.4
    private var fidgetLeft: Float = 5
    private var settled = false
    private var flat: Float = 0
    private var tapLeft: Float = 1
    private var showLeft: Float = 14
    private var shuffling = false
    private var restYaw: Float = .pi / 2
    private(set) var rear: Float = 0
    private var alarmLeft: Float = 0
    private var calmFor: Float = 0
    private var chewing = false
    private var clock: Float = 0

    init(at start: V3, ground g: CrabGround) {
        pos = V3(start.x, g.height(start.x, start.z) + Crab.stance * Crab.W, start.z)
        target = pos
        let fan: [Float] = [0.75, 0.25, -0.3, -0.8]
        let reach: [Float] = [0.56, 0.80, 0.86, 0.62]
        let length: [Float] = [0.74, 1, 0.94, 0.8]
        let lean: [Float] = [0.3, 0.1, -0.12, -0.32]
        let bow: [Float] = [0.8, 1.15, 1, 1.25]
        let hipF: [Float] = [0.30, 0.10, -0.10, -0.30]
        for side in [Float(-1), 1] {
            for i in 0..<4 {
                legs.append(Leg(
                    side: side, group: (i + (side > 0 ? 0 : 1)) % 2,
                    hip: V3(hipF[i], -0.04, side * 0.44),
                    rest: V3(hipF[i] + reach[i] * sin(fan[i]), 0, side * (0.44 + reach[i] * cos(fan[i]))),
                    stride: 0.09 * (0.9 + 0.07 * Float(i)), length: length[i],
                    lean: lean[i], bow: bow[i] * (side > 0 ? 1 : 0.9)))
            }
            claws.append(Claw(side: side, hand: Crab.carry * V3(1, 1, side), aim: Crab.carryAim * V3(1, 1, side),
                              clock: side > 0 ? 0 : 0.5))
        }
        for i in legs.indices { legs[i].foot = home(legs[i], g) }
    }

    @inline(__always) private func world(_ l: V3) -> V3 {
        pos + (F * l.x + U * l.y + S * l.z) * Crab.W
    }

    private func home(_ l: Leg, _ g: CrabGround) -> V3 {
        let f = V3(cos(yaw), 0, sin(yaw)), s = V3(-sin(yaw), 0, cos(yaw))
        // settled down, the feet stand further out from the hips
        let rest = l.hip + (l.rest - l.hip) * (1 + 0.3 * flat)
        var p = pos + (f * rest.x + s * rest.z) * Crab.W + vel * swingTime + l.nudge
        p.y = g.height(p.x, p.z)
        return p
    }

    // MARK: what it is up to

    private func pickErrand(_ rng: inout RNG, _ g: CrabGround) {
        walking = true
        legTime = 0
        detour = 0
        pace = rng.range(0.24, 0.38)
        burstLeft = rng.range(0.8, 2.4)
        if let stage = g.stage {
            inAnemone = false
            target = stage + V3(rng.range(-0.15, 0.15), 0, rng.range(-0.12, 0.12))
            return
        }
        let r = rng.uni()
        inAnemone = r < 0.1
        if inAnemone {
            // up onto the crown from behind, in among the arms
            let a = rng.range(.pi + 0.2, TAU - 0.2), e = rng.range(0.5, 0.9)
            target = V3(g.home * e * cos(a), 0, g.homeZ * e * sin(a))
            return
        }
        for _ in 0..<8 {
            if r < 0.25 {
                // out in front, right up to the glass if it likes
                let z = rng.range(min(0.95, g.zFront - 0.1), g.zFront)
                target = V3(rng.range(-1, 1) * g.reach(z), 0, z)
            } else if r < 0.47 {
                // beside the anemone, by the sea fans
                let z = rng.range(-0.8, 0.5)
                let side: Float = rng.uni() < 0.5 ? -1 : 1
                target = V3(side * rng.range(min(g.home * 1.4, g.reach(z)), g.reach(z)), 0, z)
            } else {
                // behind it: more often out on a flank, where it shows, than straight behind
                let z = rng.range(g.zBack, -g.homeZ * 1.4)
                let far = g.reach(z)
                let x = rng.uni() < 0.8 ? rng.range(min(g.home + 0.25, far), far) : rng.range(0, g.home)
                target = V3((rng.uni() < 0.5 ? -x : x), 0, z)
            }
            let d = target - pos
            if d.x * d.x + d.z * d.z > 0.5 { break }
        }
    }

    private func arrive(_ rng: inout RNG, _ g: CrabGround) {
        walking = false
        if shuffling {
            shuffling = false
            return
        }
        foraging = rng.uni() < 0.7
        settled = rng.uni() < 0.3
        busyLeft = inAnemone ? rng.range(15, 30) : rng.range(40, 90)
        if g.stage != nil { busyLeft = rng.range(8, 14) }
        fidgetLeft = rng.range(4, 10)
        restYaw = rng.range(-.pi, .pi)
    }

    /// Staying where it is: it feeds, sits a while, turns, or takes a few steps to fresh sand.
    private func fidget(_ rng: inout RNG, _ g: CrabGround) {
        fidgetLeft = rng.range(4, 10)
        let r = rng.uni()
        if r < 0.15 && !inAnemone {
            let side = V3(-sin(yaw), 0, cos(yaw)) * (rng.uni() < 0.5 ? -1 : 1)
            let p = pos + side * rng.range(0.15, 0.35)
            guard abs(p.x) < g.reach(p.z), p.z > g.zBack, p.z < g.zFront, g.spread(p.x, p.z) > 1.4 else { return }
            target = V3(p.x, 0, p.z)
            walking = true
            shuffling = true
            legTime = 0
            pace = rng.range(0.15, 0.25)
            burstLeft = 3
            pauseLeft = 0
        } else {
            foraging = r < 0.8
            // now and then it settles low and wide for a while, then gets up again
            settled = rng.uni() < 0.4
            if rng.uni() < 0.3 { restYaw = wrapAngle(yaw + rng.range(-1.2, 1.2)) }
        }
    }

    /// A fish close by: claws up, a dart sideways away from it, then stock still.
    private func watch(_ fish: Fish?, _ rng: inout RNG, _ dt: Float) {
        calmFor -= dt
        var near = false
        var from = V3.zero
        if let f = fish {
            let half = f.F * (0.45 * Fish.L)
            for p in [f.pos, f.pos + half, f.pos - half] where simd_length(p - pos) < 0.75 {
                near = true
                from = p
            }
        }
        if alarmLeft > 0 {
            alarmLeft -= dt
            if !near { alarmLeft = min(alarmLeft, 0.8) }
        } else if near && calmFor <= 0 {
            alarmLeft = rng.range(2.5, 4)
            calmFor = alarmLeft + rng.range(12, 20)
            dart = simd_dot(S, pos - from) >= 0 ? 1 : -1
            dartLeft = rng.range(0.5, 0.9)
        }
        rear += ((alarmLeft > 0 ? 1 : 0) - rear) * min(1, dt * 4)
    }

    /// The way to go that keeps clear of the anemone: along its edge until the way is open.
    private func around(_ dir: V3, _ g: CrabGround) -> V3 {
        let ahead = pos + dir * 0.4
        let here = g.spread(pos.x, pos.z)
        guard !inAnemone, here < 1.5 || g.spread(ahead.x, ahead.z) < 1.5 else {
            detour = 0
            return dir
        }
        let out = norm(V3(pos.x / (g.home * g.home), 0, pos.z / (g.homeZ * g.homeZ)), V3(0, 0, -1))
        let tangent = V3(-out.z, 0, out.x)
        if detour == 0 { detour = simd_dot(tangent, dir) >= 0 ? 1 : -1 }
        // the way is open again once it no longer leads inwards
        if simd_dot(dir, out) > 0.15 && here > 1.35 { return dir }
        return norm(tangent * detour + out * (1.45 - here) * 2)
    }

    func update(dt: Float, t: Float, rng: inout RNG, ground g: CrabGround, fish: Fish?) {
        clock = t
        watch(fish, &rng, dt)
        if g.stage != nil {
            // nobody to be startled by here, so it shows its claws now and then anyway
            showLeft -= dt
            if showLeft <= 0 {
                showLeft = rng.range(16, 24)
                alarmLeft = 3
                dart = rng.uni() < 0.5 ? 1 : -1
                dartLeft = 0.6
            }
        }

        var to = V3(target.x - pos.x, 0, target.z - pos.z)
        var dist = simd_length(to)
        if walking {
            legTime += dt
            if dist < 0.06 || legTime > 90 { arrive(&rng, g) }
        } else if rear < 0.3 {
            busyLeft -= dt
            fidgetLeft -= dt
            if busyLeft <= 0 {
                pickErrand(&rng, g)
            } else if fidgetLeft <= 0 {
                fidget(&rng, g)
            }
            to = V3(target.x - pos.x, 0, target.z - pos.z)
            dist = simd_length(to)
        }

        var dir = dist > 1e-4 ? to / dist : V3(1, 0, 0)
        var wantYaw = restYaw
        var wantSpeed: Float = 0
        if walking && rear < 0.3 {
            dir = around(dir, g)
            for post in g.posts {
                let off = V3(pos.x - post.x, 0, pos.z - post.z), gap = simd_length(off)
                if gap < 0.5 && gap > 1e-4 { dir = norm(dir + off * ((0.5 - gap) * 6 / gap), dir) }
            }
            // side on to the way it is going, whichever way round is the smaller turn
            let a = atan2(dir.z, dir.x)
            func turn(_ y: Float) -> Float { abs(wrapAngle(y - yaw)) }
            wantYaw = turn(a + .pi / 2) < turn(a - .pi / 2) ? a + .pi / 2 : a - .pi / 2
            // a run, then stock still for a moment, then another run
            if pauseLeft > 0 {
                pauseLeft -= dt
            } else {
                burstLeft -= dt
                if burstLeft <= 0 {
                    pauseLeft = rng.range(0.5, 2.6)
                    burstLeft = rng.range(0.8, 2.4)
                }
                wantSpeed = clampf(dist * 1.5, 0.05, pace)
            }
        }
        let turning: Float = walking ? 1.5 : 0.7
        let wantRate = clampf(wrapAngle(wantYaw - yaw) * 2.5, -turning, turning)
        yawRate += (wantRate - yawRate) * min(1, dt * 5)
        yaw = wrapAngle(yaw + yawRate * dt)

        let flatS = V3(-sin(yaw), 0, cos(yaw))
        // it only runs sideways: until it has turned, it stays put
        wantSpeed *= smooth(0.75, 0.97, abs(simd_dot(flatS, dir)))
        speed += (wantSpeed - speed) * min(1, dt * 6)
        vel = dir * speed
        if dartLeft > 0 {
            dartLeft -= dt
            let p = pos + flatS * (dart * 0.1)
            if abs(p.x) < g.reach(p.z) + 0.2, p.z < g.zFront, p.z > g.zBack {
                vel = flatS * (dart * 0.45 * smooth(0, 0.15, dartLeft))
            }
        }
        pos += vel * dt

        if lively && speed < 0.02 && rear < 0.3 {
            // never quite still: it shifts its weight and lifts a foot now and then
            pos += flatS * (0.011 * cos(t * 0.9) * 0.9 * dt)
            yaw += 0.035 * cos(t * 0.6) * 0.6 * dt
        }
        stepLegs(dt, &rng, g)

        // it sinks down slowly and is up at once
        let low = !walking && rear < 0.3 && (settled || !foraging)
        flat += ((low ? 1 : 0) - flat) * min(1, dt * (low ? 1.2 : 4))
        var floor: Float = 0
        for l in legs { floor += g.height(l.foot.x, l.foot.z) }
        var wantY = floor / Float(legs.count) + Crab.stance * Crab.W * (1 + 0.22 * rear) * (1 - 0.3 * flat)
        if lively { wantY += 0.006 * sin(t * 1.7) }
        pos.y += (wantY - pos.y) * min(1, dt * 6)

        let e: Float = 0.12
        let n = norm(V3(g.height(pos.x - e, pos.z) - g.height(pos.x + e, pos.z), 2 * e,
                        g.height(pos.x, pos.z - e) - g.height(pos.x, pos.z + e)))
        slope += (n - slope) * min(1, dt * 3)
        let up = norm(slope)
        let fwd = norm(V3(cos(yaw), 0, sin(yaw)) - up * simd_dot(V3(cos(yaw), 0, sin(yaw)), up), V3(0, 0, 1))
        // rearing up lifts the front
        let tip = 0.3 * rear
        F = fwd * cos(tip) + up * sin(tip)
        U = up * cos(tip) - fwd * sin(tip)
        S = simd_cross(F, U)

        moveClaws(dt, &rng, g)
        layBones()

        nextBlink -= dt
        if nextBlink <= 0 {
            nextBlink = rng.range(4, 11)
            blink[rng.int(2)] = 1
        }
        for i in 0..<2 { blink[i] = max(0, blink[i] - dt * 1.6) }
    }

    /// Two sets of four take turns: a foot stays where it was put until the body has left it behind.
    private func stepLegs(_ dt: Float, _ rng: inout RNG, _ g: CrabGround) {
        let pace = simd_length(vel)
        tapLeft -= dt
        if lively && pace < 0.02 && tapLeft <= 0 && !legs.contains(where: { $0.swing < 1 }) {
            tapLeft = rng.range(0.5, 2)
            let k = rng.int(legs.count)
            legs[k].nudge = V3(rng.range(-0.035, 0.035), 0, rng.range(-0.035, 0.035))
            legs[k].from = legs[k].foot
            legs[k].swing = 0
        }
        let longer = 1 + 1.2 * min(pace / 0.4, 1)
        swingTime = clampf(0.07 * longer / max(pace, 0.02), 0.12, 0.4)
        var swinging = [0, 0]
        for l in legs where l.swing < 0.75 { swinging[l.group] += 1 }
        for i in legs.indices {
            var l = legs[i]
            let h = home(l, g)
            if l.swing >= 1 {
                let dx = h.x - l.foot.x, dz = h.z - l.foot.z
                let off = (dx * dx + dz * dz).squareRoot()
                let stride = l.stride * longer
                if (off > stride && swinging[1 - l.group] == 0) || off > 2.2 * stride {
                    l.from = l.foot
                    l.swing = 0
                    swinging[l.group] += 1
                }
            }
            if l.swing < 1 {
                l.swing = min(1, l.swing + dt / swingTime)
                l.foot = lerp(l.from, h, smooth(0, 1, l.swing)) + V3(0, 0.045 * sin(.pi * l.swing), 0)
            }
            legs[i] = l
        }
    }

    private func moveClaws(_ dt: Float, _ rng: inout RNG, _ g: CrabGround) {
        // it picks at the sand whenever it stands still for long enough
        let feeding = rear < 0.3 && (walking ? pauseLeft > 0.9 : foraging)
        chewing = false
        for i in claws.indices {
            var c = claws[i]
            var hand = Crab.carry
            var aim = Crab.carryAim
            var open: Float = 0.6
            if rear > 0.3 {
                hand = V3(0.30, 0.50, 0.80)
                aim = V3(0.15, 1, 0.25)
                open = 1.0
            } else if feeding {
                c.clock += dt / 1.7
                if c.clock >= 1 {
                    c.clock -= 1
                    c.spot = V3(rng.range(-0.06, 0.1), 0, rng.range(-0.1, 0.12))
                }
                let down = V3(0.78, 0, 0.5) + c.spot
                let at = world(V3(down.x, 0, down.z * c.side))
                let sand = max((g.height(at.x, at.z) - pos.y) / Crab.W + 0.27, -0.2)
                if c.clock < 0.42 {
                    hand = V3(down.x, sand, down.z)
                    aim = V3(0.45, -0.8, -0.35)
                    open = c.clock < 0.3 ? 0.9 : 0.12
                } else if c.clock < 0.8 {
                    hand = V3(0.62, -0.10, 0.42)
                    aim = V3(0.1, 0.05, -1)
                    open = 0.12
                    chewing = chewing || c.clock > 0.55
                }
            }
            hand.z *= c.side
            aim.z *= c.side
            c.hand += (hand - c.hand) * min(1, dt * 7)
            c.aim += (aim - c.aim) * min(1, dt * 7)
            c.open += (open - c.open) * min(1, dt * 8)
            claws[i] = c
        }
    }

    private func joints(_ l: Leg) -> (hip: V3, knee: V3, shin: V3, foot: V3) {
        let W = Crab.W
        let hip = world(l.hip)
        let upper = Crab.upperLeg * l.length * W, lower = Crab.lowerLeg * l.length * W
        // over an edge the foot hangs where the leg ends
        let span = l.foot - hip
        let foot = hip + span * min(1, (upper + lower) * 0.98 / max(simd_length(span), 1e-4))
        let knee = joint(hip, foot, upper, lower, bend: U + S * (0.25 * l.side) + F * l.lean)
        return (hip, knee, lerp(knee, foot, 0.55) + S * (0.03 * W * l.side), foot)
    }

    private func joints(_ c: Claw) -> (shoulder: V3, elbow: V3, wrist: V3, hand: V3, dir: V3) {
        let W = Crab.W
        let sh = world(Crab.shoulder * V3(1, 1, c.side))
        let hand = world(c.hand)
        let dir = norm(F * c.aim.x + U * c.aim.y + S * c.aim.z, F)
        let wrist = hand - dir * (0.17 * W)
        let elbow = joint(sh, wrist, Crab.upperArm * W, Crab.forearm * W, bend: S * c.side - F * 0.3 + U * 0.2)
        return (sh, elbow, wrist, hand, dir)
    }

    /// The legs and claws as rods, for whatever has to make room for them.
    private func layBones() {
        let W = Crab.W
        bones.removeAll(keepingCapacity: true)
        for l in legs {
            let j = joints(l)
            bones.append(Bone(a: j.hip, b: j.knee, r: 0.1 * W))
            bones.append(Bone(a: j.knee, b: j.foot, r: 0.07 * W))
        }
        for c in claws {
            let j = joints(c)
            bones.append(Bone(a: j.shoulder, b: j.elbow, r: 0.07 * W))
            bones.append(Bone(a: j.elbow, b: j.wrist, r: 0.07 * W))
            bones.append(Bone(a: j.wrist, b: j.hand + j.dir * (0.4 * W), r: 0.13 * W))
        }
    }

    func pushOut(_ p: V3, margin: Float) -> V3? {
        let d = p - pos
        let far = 1.7 * Crab.W + margin
        if simd_length_squared(d) > far * far { return nil }
        let lx = simd_dot(d, F), ly = simd_dot(d, U), lz = simd_dot(d, S)
        let a = 0.45 * Crab.W + margin, b = 0.32 * Crab.W + margin, c = 0.52 * Crab.W + margin
        let q = (lx * lx) / (a * a) + (ly * ly) / (b * b) + (lz * lz) / (c * c)
        if q < 1 && q > 1e-6 {
            let k = 1 / q.squareRoot()
            return pos + F * (lx * k) + U * (ly * k) + S * (lz * k)
        }
        for bone in bones {
            let ab = bone.b - bone.a
            let t = clamp01(simd_dot(p - bone.a, ab) / max(simd_length_squared(ab), 1e-8))
            let nearest = bone.a + ab * t
            let off = p - nearest, len = simd_length(off), reach = bone.r + margin
            if len < reach && len > 1e-5 { return nearest + off * (reach / len) }
        }
        return nil
    }

    // MARK: drawing

    /// Colour of the shell at a local point, or of an eye. `mark` is 1 on the mouth and 2 on a pupil.
    func skin(_ p: V3, eye: Bool) -> (color: V3, mark: Int) {
        if eye { return p.x > 0.86 ? (Crab.pupil, 2) : (Crab.eyeTint, 0) }
        if p.x > 0.12 && p.y < 0.09 {
            if abs(p.z) < 0.13 && p.y < 0.02 && p.y > -0.13 { return (Crab.deep, 1) }
            return (Crab.face, 0)
        }
        if p.y < -0.02 { return (lerp(Crab.deep, Crab.orange, 0.45), 0) }
        let mottle = vnoise(p.x * 9 + 3, p.z * 9)
        return (lerp(lerp(Crab.deep, Crab.red, smooth(-0.05, 0.16, p.y)), Crab.orange, 0.5 * smooth(0.55, 0.8, mottle)), 0)
    }

    /// Colour along a limb: 0...1 runs down a leg to its toe, 2...3 along a claw to the tips of its fingers.
    static func limbColor(_ tone: Float) -> V3 {
        if tone >= 2 { return lerp(red, pale, smooth(2.15, 2.75, tone)) }
        // red thigh, orange shin, a pale last joint with a dark tip, and a light band at each joint
        var c = tone < 0.45 ? lerp(red, orange, tone / 0.45 * 0.5) : lerp(orange, yellow, (tone - 0.45) / 0.55)
        for at in [Float(0.4), 0.8] { c = lerp(c, pale, 0.55 * smooth(0.06, 0.01, abs(tone - at))) }
        return lerp(c, deep, smooth(0.93, 1, tone))
    }

    var mouthGlyph: UInt8 {
        guard chewing else { return ch("=") }
        return Int(clock * 5) & 1 == 0 ? ch("w") : ch("v")
    }

    @inline(__always) private func sgnpow(_ x: Float, _ e: Float) -> Float {
        x < 0 ? -pow(-x, e) : pow(x, e)
    }

    /// The joint of a limb of two bones from `a` to `b`, bent towards `bend`.
    private func joint(_ a: V3, _ b: V3, _ la: Float, _ lb: Float, bend: V3) -> V3 {
        let ab = b - a
        let d = clampf(simd_length(ab), abs(la - lb) + 1e-3, la + lb - 1e-3)
        let dir = norm(ab, V3(1, 0, 0))
        let along = (la * la + d * d - lb * lb) / (2 * d)
        let out = max(la * la - along * along, 0).squareRoot()
        return a + dir * along + norm(bend - dir * simd_dot(bend, dir)) * out
    }

    private func shade(_ p: V3, _ n: V3, _ cam: Camera, _ time: Float) -> Float {
        let head = max(0, simd_dot(n, norm(cam.pos - p)))
        var l = 0.32 + 0.5 * max(0, simd_dot(n, lightDir)) + 0.3 * head * head
        l *= 0.84 + 0.32 * vnoise(p.x * 3.1 + time * 0.9, p.y * 2.2 + p.z * 3.1 - time * 0.6)
        return min(l, 1)
    }

    /// A closed surface from rings of points, the first and the last ring being its two ends.
    private func surface(_ buf: CellBuffer, _ cam: Camera, _ P: [V3], _ LP: [V3], rings: Int, around: Int,
                         centre: V3, oid: UInt16, time: Float) {
        var V = [Vtx](repeating: Vtx(s: .zero, lum: 0, p: .zero), count: rings * around)
        for i in 0..<rings {
            let ia = max(i - 1, 0), ib = min(i + 1, rings - 1)
            for j in 0..<around {
                let k = i * around + j
                let ja = (j + around - 1) % around, jb = (j + 1) % around
                let out = norm(P[k] - centre)
                var n = norm(simd_cross(P[i * around + jb] - P[i * around + ja], P[ib * around + j] - P[ia * around + j]), out)
                if simd_dot(n, out) < 0 { n = -n }
                if i == 0 || i == rings - 1 { n = out }
                let sp = cam.project(P[k])
                V[k] = Vtx(s: sp, lum: shade(P[k], n, cam, time) * (0.5 + 0.5 * fog(sp.z)), p: LP[k])
            }
        }
        for i in 0..<(rings - 1) {
            for j in 0..<around {
                let jb = (j + 1) % around
                let a = V[i * around + j], b = V[(i + 1) * around + j]
                let c = V[i * around + jb], d = V[(i + 1) * around + jb]
                buf.tri(a, b, c, mat: Mat.shell, oid: oid)
                buf.tri(c, b, d, mat: Mat.shell, oid: oid)
            }
        }
    }

    func draw(_ buf: CellBuffer, _ cam: Camera, time: Float) {
        let W = Crab.W

        // the shell: flat, squarish, higher above than below
        let NA = 10, NT = 20
        var P = [V3](repeating: .zero, count: NA * NT)
        var LP = P
        for i in 0..<NA {
            let a = Float(i) / Float(NA - 1) * .pi
            let r = pow(sin(a), 0.55), ca = cos(a)
            let u = ca >= 0 ? 0.30 * pow(ca, 0.8) : 0.22 * ca
            for j in 0..<NT {
                let phi = Float(j) / Float(NT) * TAU
                let lp = V3(0.43 * r * sgnpow(sin(phi), 0.7), u, 0.5 * r * sgnpow(cos(phi), 0.7))
                LP[i * NT + j] = lp
                P[i * NT + j] = world(lp)
            }
        }
        surface(buf, cam, P, LP, rings: NA, around: NT, centre: pos, oid: Crab.shellOid, time: time)

        // eyes on stalks at the front corners; now and then one folds down
        for (i, side) in [Float(-1), 1].enumerated() {
            let fold = smooth(0, 0.5, blink[i]) * smooth(1, 0.5, blink[i])
            let base = world(V3(0.38, 0.2, side * 0.27))
            let eye = world(V3(0.44, 0.3 + 0.25 * (1 - 0.8 * fold), side * (0.29 - 0.16 * fold)))
            tube(buf, cam, [base, eye], [0.045 * W, 0.04 * W], [0.5, 0.5], oid: Crab.limbOid + 30 + UInt16(i), time: time)
            let R = 6, K = 8
            var Q = [V3](repeating: .zero, count: R * K)
            var LQ = Q
            for r in 0..<R {
                let a = Float(r) / Float(R - 1) * .pi
                for k in 0..<K {
                    let ang = Float(k) / Float(K) * TAU
                    let lp = V3(sin(a) * cos(ang), cos(a), sin(a) * sin(ang))
                    LQ[r * K + k] = lp
                    Q[r * K + k] = eye + (F * lp.x + U * lp.y + S * lp.z) * (0.095 * W)
                }
            }
            surface(buf, cam, Q, LQ, rings: R, around: K, centre: eye, oid: Crab.eyeOid + UInt16(i), time: time)
        }

        for (i, l) in legs.enumerated() {
            let (hip, knee, _, foot) = joints(l)
            // legs on the far side stand in the shade of the shell
            // and each leg is lit a little differently from the next, so they do not merge
            let lit: Float = (simd_dot(foot - pos, cam.pos - pos) > 0 ? 1 : 0.7) * (i % 2 == 0 ? 1 : 0.8)
            let (pts, rad, tone) = legCurve(hip, knee, foot, l)
            tube(buf, cam, pts, rad, tone, oid: Crab.limbOid + UInt16(i), lit: lit, time: time)
        }

        for (i, c) in claws.enumerated() {
            let n = UInt16(i)
            let (sh, elbow, wrist, hand, dir) = joints(c)
            tube(buf, cam, [sh, elbow, wrist], [0.07 * W, 0.065 * W, 0.06 * W], [0.05, 0.15, 0.25],
                 oid: Crab.limbOid + 10 + n, time: time)

            // raised claws open towards each other, lowered ones upwards
            let wide = lerp(U, S * -c.side, rear)
            let across = norm(wide - dir * simd_dot(wide, dir), U)
            func at(_ along: Float, _ off: Float) -> V3 { hand + (dir * along + across * off) * W }

            // the palm runs into the finger that does not move
            tube(buf, cam, [at(-0.17, 0), at(-0.05, 0.01), at(0.09, -0.02), at(0.23, -0.1), at(0.4, -0.09)],
                 [0.07 * W, 0.13 * W, 0.115 * W, 0.06 * W, 0.018 * W], [2.0, 2.1, 2.3, 2.7, 3.0],
                 oid: Crab.limbOid + 12 + n, time: time)

            let hinge = at(0.09, 0.07)
            let along = dir * cos(c.open) + across * sin(c.open)
            let out = across * cos(c.open) - dir * sin(c.open)
            tube(buf, cam, [hinge, hinge + (along * 0.15 + out * 0.035) * W, hinge + along * (0.32 * W)],
                 [0.065 * W, 0.05 * W, 0.014 * W], [2.4, 2.7, 3.0], oid: Crab.limbOid + 14 + n, time: time)
        }
    }

    /// A leg as it is drawn: the thigh arched, the knee rounded, the shin bowed outwards and the
    /// last joint hooked down, each part thicker in its middle than at its joints.
    private func legCurve(_ hip: V3, _ knee: V3, _ foot: V3, _ l: Leg) -> ([V3], [Float], [Float]) {
        let W = Crab.W
        let out = norm(V3(foot.x - hip.x, 0, foot.z - hip.z), S * l.side)
        let ctl = [
            hip,
            lerp(hip, knee, 0.5) + U * (0.04 * l.bow * W),
            knee - U * (0.02 * W),
            lerp(knee, foot, 0.5) + out * (0.06 * l.bow * W) + U * (0.02 * W),
            lerp(knee, foot, 0.82) + out * (0.04 * l.bow * W),
            foot,
        ]
        // how thick it is at each of those, and half way between them
        let thick: [Float] = [0.09, 0.105, 0.1, 0.088, 0.066, 0.08, 0.076, 0.06, 0.044, 0.046, 0.016]
        var pts = [V3](), rad = [Float](), tone = [Float]()
        let spans = ctl.count - 1
        for k in 0..<spans {
            let p0 = ctl[max(k - 1, 0)], p1 = ctl[k], p2 = ctl[k + 1], p3 = ctl[min(k + 2, spans)]
            for step in 0..<2 {
                let t = Float(step) / 2, t2 = t * t, t3 = t2 * t
                pts.append(((p1 * 2) + (p2 - p0) * t + (p0 * 2 - p1 * 5 + p2 * 4 - p3) * t2
                    + (p1 * 3 - p0 - p2 * 3 + p3) * t3) * 0.5)
                rad.append(thick[k * 2 + step] * W)
                tone.append(Float(k * 2 + step) / Float(spans * 2))
            }
        }
        pts.append(foot)
        rad.append(thick[spans * 2] * W)
        tone.append(1)
        return (pts, rad, tone)
    }

    /// A round limb through `pts`, as thick as `rad` at each of them; `tone` picks the colour along it.
    private func tube(_ buf: CellBuffer, _ cam: Camera, _ pts: [V3], _ rad: [Float], _ tone: [Float],
                      oid: UInt16, lit: Float = 1, time: Float) {
        let n = pts.count, K = 8
        var ring = [(s: V3, lum: Float)](repeating: (.zero, 0), count: n * K)
        var sc = [V3](repeating: .zero, count: n)
        var mid = [Float](repeating: 0, count: n)
        for k in 0..<n { sc[k] = cam.project(pts[k]) }
        for k in 0..<n {
            let T = norm(pts[min(k + 1, n - 1)] - pts[max(k - 1, 0)])
            let e1 = norm(simd_cross(T, norm(cam.pos - pts[k])), V3(1, 0, 0))
            let e2 = simd_cross(e1, T)
            let dim = lit * (0.5 + 0.5 * fog(sc[k].z))
            mid[k] = shade(pts[k], e2, cam, time) * dim
            for j in 0..<K {
                let ang = Float(j) / Float(K) * TAU
                let nrm = e1 * cos(ang) + e2 * sin(ang)
                let p = pts[k] + nrm * rad[k]
                ring[k * K + j] = (cam.project(p), shade(p, nrm, cam, time) * dim)
            }
        }
        for k in 0..<(n - 1) {
            // which way this stretch runs on the grid, for the strokes it is drawn with
            let ax = sc[k + 1].x - sc[k].x, ay = sc[k + 1].y - sc[k].y
            let al = max((ax * ax + ay * ay).squareRoot(), 1e-4)
            let pa = V3(tone[k], ax / al, ay / al), pb = V3(tone[k + 1], ax / al, ay / al)
            for j in 0..<K {
                let jb = (j + 1) % K
                let v0 = Vtx(s: ring[k * K + j].s, lum: ring[k * K + j].lum, p: pa)
                let v1 = Vtx(s: ring[(k + 1) * K + j].s, lum: ring[(k + 1) * K + j].lum, p: pb)
                let v2 = Vtx(s: ring[k * K + jb].s, lum: ring[k * K + jb].lum, p: pa)
                let v3 = Vtx(s: ring[(k + 1) * K + jb].s, lum: ring[(k + 1) * K + jb].lum, p: pb)
                buf.tri(v0, v1, v2, mat: Mat.limb, oid: oid)
                buf.tri(v2, v1, v3, mat: Mat.limb, oid: oid)
            }
            // the centre line keeps a limb thinner than a cell from breaking up
            var p0 = sc[k], p1 = sc[k + 1]
            p0.z += 0.01
            p1.z += 0.01
            buf.thread(p0, p1, mat: Mat.limb, oid: oid, lumA: mid[k], lumB: mid[k + 1], par: (pa + pb) / 2)
        }
    }
}
