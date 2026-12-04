import Foundation
import simd

/// The floor of the reef: dunes and a rise with the low body of the anemone on top of it.
/// Everything stands on it and it hides what is behind its crests.
final class Seabed {
    private static let cell: Float = 0.06
    private static let x0: Float = -12
    private static let z0: Float = -12
    private let nx: Int
    private let nz: Int
    private var grid: [Float]
    let rx: Float
    let rz: Float
    /// plain sand, no anemone
    let bare: Bool

    init(rx: Float, rz: Float, seed: UInt64, bare: Bool = false) {
        self.rx = rx
        self.rz = rz
        self.bare = bare
        nx = Int(24 / Seabed.cell) + 1
        nz = Int(17.4 / Seabed.cell) + 1
        grid = [Float](repeating: 0, count: nx * nz)
        let ox = Float(seed % 977) * 0.37, oz = Float(seed % 613) * 0.41
        let near: Float = seed & 1 == 0 ? 1 : -1
        for j in 0..<nz {
            let z = Seabed.z0 + Float(j) * Seabed.cell
            // one dune close to the eye, off to a side
            let front = 0.24 * exp(-pow((z - 3.1) / 0.9, 2))
            for i in 0..<nx {
                let x = Seabed.x0 + Float(i) * Seabed.cell
                let e = spread(x, z)
                let dunes = 0.2 * (vnoise(x * 0.33 + ox, z * 0.26 + oz) - 0.5)
                    + 0.16 * (vnoise(x * 0.85 + oz, z * 0.7 + ox) - 0.5)
                    + 0.04 * (vnoise(x * 2.1 + ox, z * 1.7 + oz) - 0.5)
                let rise = bare ? 0 : 0.14 * exp(-e * e / 5)
                // level ground where the anemone stands
                grid[j * nx + i] = dunes * (0.25 + 0.75 * smooth(1.05, 1.9, e)) + rise
                    + (bare ? 0 : front * smooth(0.1, 0.9, near * x) + Seabed.body(e))
            }
        }
    }

    /// 1 on the edge of the anemone's body, less inside it.
    @inline(__always) func spread(_ x: Float, _ z: Float) -> Float {
        let ex = x / rx, ez = z / rz
        return (ex * ex + ez * ez).squareRoot()
    }

    private static func body(_ e: Float) -> Float {
        (0.03 + 0.14 * max(1 - e * e, 0).squareRoot()) * smooth(1.12, 0.92, e)
    }

    func height(_ x: Float, _ z: Float) -> Float {
        let fx = clampf((x - Seabed.x0) / Seabed.cell, 0, Float(nx - 1) - 0.001)
        let fz = clampf((z - Seabed.z0) / Seabed.cell, 0, Float(nz - 1) - 0.001)
        let i = Int(fx), j = Int(fz)
        let u = fx - Float(i), v = fz - Float(j)
        let k = j * nx + i
        return lerp(lerp(grid[k], grid[k + 1], u), lerp(grid[k + nx], grid[k + nx + 1], u), v)
    }

    /// How steeply it rises to the right and towards the eye.
    func slope(_ x: Float, _ z: Float) -> (x: Float, z: Float) {
        let d = Seabed.cell
        return ((height(x + d, z) - height(x - d, z)) / (2 * d), (height(x, z + d) - height(x, z - d)) / (2 * d))
    }
}
