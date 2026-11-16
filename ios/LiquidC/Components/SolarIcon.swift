import SwiftUI

enum SolarIconKind: Sendable {
    case calendar
    case widget
    case dumbbell
    case codeSquare
    case bookBookmark
    case addCircle
    case documentText
    case penSquare
    case gallery
    case archive
    case refresh
    case logout
    case closeCircle
    case mail
    case lock
    case settings
    case chartSquare

    static func forCategory(_ id: String) -> SolarIconKind {
        switch id {
        case "cat_fisica": return .dumbbell
        case "cat_pc": return .codeSquare
        case "cat_estudio": return .bookBookmark
        default: return .widget
        }
    }
}

struct SolarIcon: View {
    let kind: SolarIconKind
    var size: CGFloat = 16
    var color: Color = .white
    var lineWidth: CGFloat = 1.65

    var body: some View {
        Canvas { context, canvasSize in
            let scale = min(canvasSize.width, canvasSize.height) / 24.0
            var path = Path()

            switch kind {
            case .calendar:
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 4 * scale, width: 19 * scale, height: 17.5 * scale), cornerSize: CGSize(width: 4.5 * scale, height: 4.5 * scale))
                path.move(to: CGPoint(x: 2.5 * scale, y: 9 * scale))
                path.addLine(to: CGPoint(x: 21.5 * scale, y: 9 * scale))
                path.move(to: CGPoint(x: 7.5 * scale, y: 2.2 * scale))
                path.addLine(to: CGPoint(x: 7.5 * scale, y: 4.2 * scale))
                path.move(to: CGPoint(x: 16.5 * scale, y: 2.2 * scale))
                path.addLine(to: CGPoint(x: 16.5 * scale, y: 4.2 * scale))

            case .widget:
                path.addEllipse(in: CGRect(x: 2.5 * scale, y: 2.5 * scale, width: 8 * scale, height: 8 * scale))
                path.addEllipse(in: CGRect(x: 13.5 * scale, y: 13.5 * scale, width: 8 * scale, height: 8 * scale))
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 13.5 * scale, width: 8 * scale, height: 8 * scale), cornerSize: CGSize(width: 2.2 * scale, height: 2.2 * scale))
                path.addRoundedRect(in: CGRect(x: 13.5 * scale, y: 2.5 * scale, width: 8 * scale, height: 8 * scale), cornerSize: CGSize(width: 2.2 * scale, height: 2.2 * scale))

            case .dumbbell:
                path.move(to: CGPoint(x: 8.5 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 12 * scale, y: 8.5 * scale))
                path.move(to: CGPoint(x: 15.5 * scale, y: 11.5 * scale))
                path.addLine(to: CGPoint(x: 11.5 * scale, y: 15.5 * scale))
                path.addRoundedRect(in: CGRect(x: 3.5 * scale, y: 11.5 * scale, width: 9 * scale, height: 9 * scale), cornerSize: CGSize(width: 2.5 * scale, height: 2.5 * scale))
                path.addRoundedRect(in: CGRect(x: 11.5 * scale, y: 3.5 * scale, width: 9 * scale, height: 9 * scale), cornerSize: CGSize(width: 2.5 * scale, height: 2.5 * scale))

            case .codeSquare:
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 2.5 * scale, width: 19 * scale, height: 19 * scale), cornerSize: CGSize(width: 5 * scale, height: 5 * scale))
                path.move(to: CGPoint(x: 8.5 * scale, y: 9 * scale))
                path.addLine(to: CGPoint(x: 6 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 8.5 * scale, y: 15 * scale))
                path.move(to: CGPoint(x: 15.5 * scale, y: 9 * scale))
                path.addLine(to: CGPoint(x: 18 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 15.5 * scale, y: 15 * scale))
                path.move(to: CGPoint(x: 13.2 * scale, y: 7.5 * scale))
                path.addLine(to: CGPoint(x: 10.8 * scale, y: 16.5 * scale))

            case .bookBookmark:
                path.addRoundedRect(in: CGRect(x: 4 * scale, y: 2.5 * scale, width: 16 * scale, height: 19 * scale), cornerSize: CGSize(width: 3.5 * scale, height: 3.5 * scale))
                path.move(to: CGPoint(x: 9 * scale, y: 2.5 * scale))
                path.addLine(to: CGPoint(x: 9 * scale, y: 11 * scale))
                path.addLine(to: CGPoint(x: 11 * scale, y: 9.5 * scale))
                path.addLine(to: CGPoint(x: 13 * scale, y: 11 * scale))
                path.addLine(to: CGPoint(x: 13 * scale, y: 2.5 * scale))

            case .addCircle:
                path.addEllipse(in: CGRect(x: 2 * scale, y: 2 * scale, width: 20 * scale, height: 20 * scale))
                path.move(to: CGPoint(x: 12 * scale, y: 8.5 * scale))
                path.addLine(to: CGPoint(x: 12 * scale, y: 15.5 * scale))
                path.move(to: CGPoint(x: 8.5 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 15.5 * scale, y: 12 * scale))

            case .documentText:
                path.addRoundedRect(in: CGRect(x: 3.5 * scale, y: 2.5 * scale, width: 17 * scale, height: 19 * scale), cornerSize: CGSize(width: 4 * scale, height: 4 * scale))
                path.move(to: CGPoint(x: 8 * scale, y: 8 * scale))
                path.addLine(to: CGPoint(x: 16 * scale, y: 8 * scale))
                path.move(to: CGPoint(x: 8 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 16 * scale, y: 12 * scale))
                path.move(to: CGPoint(x: 8 * scale, y: 16 * scale))
                path.addLine(to: CGPoint(x: 13 * scale, y: 16 * scale))

            case .penSquare:
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 4 * scale, width: 16 * scale, height: 17 * scale), cornerSize: CGSize(width: 4 * scale, height: 4 * scale))
                path.move(to: CGPoint(x: 19.5 * scale, y: 3.5 * scale))
                path.addLine(to: CGPoint(x: 10 * scale, y: 13 * scale))

            case .gallery:
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 2.5 * scale, width: 19 * scale, height: 19 * scale), cornerSize: CGSize(width: 4.5 * scale, height: 4.5 * scale))
                path.addEllipse(in: CGRect(x: 14 * scale, y: 6 * scale, width: 3.8 * scale, height: 3.8 * scale))
                path.move(to: CGPoint(x: 4.5 * scale, y: 16 * scale))
                path.addLine(to: CGPoint(x: 9 * scale, y: 11.5 * scale))
                path.addLine(to: CGPoint(x: 13.5 * scale, y: 15.5 * scale))
                path.addLine(to: CGPoint(x: 16.5 * scale, y: 13 * scale))
                path.addLine(to: CGPoint(x: 19.5 * scale, y: 16.5 * scale))

            case .archive:
                path.addRoundedRect(in: CGRect(x: 3 * scale, y: 6.5 * scale, width: 18 * scale, height: 14.5 * scale), cornerSize: CGSize(width: 3.5 * scale, height: 3.5 * scale))
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 3 * scale, width: 19 * scale, height: 3.5 * scale), cornerSize: CGSize(width: 1.5 * scale, height: 1.5 * scale))
                path.move(to: CGPoint(x: 9.5 * scale, y: 13.5 * scale))
                path.addLine(to: CGPoint(x: 11.2 * scale, y: 15.2 * scale))
                path.addLine(to: CGPoint(x: 14.8 * scale, y: 11.5 * scale))

            case .refresh:
                path.addArc(center: CGPoint(x: 12 * scale, y: 12 * scale), radius: 8.5 * scale, startAngle: .degrees(-150), endAngle: .degrees(140), clockwise: false)
                path.move(to: CGPoint(x: 18 * scale, y: 4.5 * scale))
                path.addLine(to: CGPoint(x: 20.5 * scale, y: 7.5 * scale))
                path.addLine(to: CGPoint(x: 16.5 * scale, y: 8.2 * scale))

            case .logout:
                path.move(to: CGPoint(x: 10 * scale, y: 6 * scale))
                path.addLine(to: CGPoint(x: 10 * scale, y: 3.5 * scale))
                path.addLine(to: CGPoint(x: 20.5 * scale, y: 3.5 * scale))
                path.addLine(to: CGPoint(x: 20.5 * scale, y: 20.5 * scale))
                path.addLine(to: CGPoint(x: 10 * scale, y: 20.5 * scale))
                path.addLine(to: CGPoint(x: 10 * scale, y: 18 * scale))
                path.move(to: CGPoint(x: 15 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 3 * scale, y: 12 * scale))
                path.move(to: CGPoint(x: 6.5 * scale, y: 8.5 * scale))
                path.addLine(to: CGPoint(x: 3 * scale, y: 12 * scale))
                path.addLine(to: CGPoint(x: 6.5 * scale, y: 15.5 * scale))

            case .closeCircle:
                path.addEllipse(in: CGRect(x: 2 * scale, y: 2 * scale, width: 20 * scale, height: 20 * scale))
                path.move(to: CGPoint(x: 9.5 * scale, y: 9.5 * scale))
                path.addLine(to: CGPoint(x: 14.5 * scale, y: 14.5 * scale))
                path.move(to: CGPoint(x: 14.5 * scale, y: 9.5 * scale))
                path.addLine(to: CGPoint(x: 9.5 * scale, y: 14.5 * scale))

            case .mail:
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 4.5 * scale, width: 19 * scale, height: 15 * scale), cornerSize: CGSize(width: 3.5 * scale, height: 3.5 * scale))
                path.move(to: CGPoint(x: 5.5 * scale, y: 8 * scale))
                path.addLine(to: CGPoint(x: 12 * scale, y: 12.5 * scale))
                path.addLine(to: CGPoint(x: 18.5 * scale, y: 8 * scale))

            case .lock:
                path.addRoundedRect(in: CGRect(x: 3.5 * scale, y: 10 * scale, width: 17 * scale, height: 11 * scale), cornerSize: CGSize(width: 3.5 * scale, height: 3.5 * scale))
                path.move(to: CGPoint(x: 7.5 * scale, y: 10 * scale))
                path.addLine(to: CGPoint(x: 7.5 * scale, y: 7 * scale))
                path.addArc(center: CGPoint(x: 12 * scale, y: 7 * scale), radius: 4.5 * scale, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
                path.addLine(to: CGPoint(x: 16.5 * scale, y: 10 * scale))
                path.move(to: CGPoint(x: 12 * scale, y: 14 * scale))
                path.addLine(to: CGPoint(x: 12 * scale, y: 17 * scale))

            case .settings:
                // Solar settings-linear exact curved 6-tooth gear
                path.addEllipse(in: CGRect(x: 9 * scale, y: 9 * scale, width: 6 * scale, height: 6 * scale))
                func pt(_ x: Double, _ y: Double) -> CGPoint {
                    CGPoint(x: x * scale, y: y * scale)
                }
                path.move(to: pt(12.0005, 2))
                path.addCurve(to: pt(13.7658, 2.15224), control1: pt(12.9324, 2), control2: pt(13.3983, 2))
                path.addCurve(to: pt(14.8482, 3.23463), control1: pt(14.2559, 2.35523), control2: pt(14.6452, 2.74458))
                path.addCurve(to: pt(14.9914, 4.09794), control1: pt(14.9409, 3.45833), control2: pt(14.9772, 3.71848))
                path.addCurve(to: pt(15.7816, 5.45096), control1: pt(15.0122, 4.65566), control2: pt(15.2982, 5.17191))
                path.addCurve(to: pt(17.3484, 5.4588), control1: pt(16.2649, 5.73002), control2: pt(16.855, 5.71959))
                path.addCurve(to: pt(18.1676, 5.15109), control1: pt(17.6841, 5.28136), control2: pt(17.9276, 5.18269))
                path.addCurve(to: pt(19.6462, 5.54727), control1: pt(18.6935, 5.08185), control2: pt(19.2254, 5.22436))
                path.addCurve(to: pt(20.6607, 7), control1: pt(19.9618, 5.78945), control2: pt(20.1948, 6.19297))
                path.addCurve(to: pt(21.4116, 8.60497), control1: pt(21.1267, 7.80703), control2: pt(21.3596, 8.21055))
                path.addCurve(to: pt(21.0154, 10.0835), control1: pt(21.4808, 9.13087), control2: pt(21.3383, 9.66273))
                path.addCurve(to: pt(20.3392, 10.6392), control1: pt(20.868, 10.2757), control2: pt(20.6608, 10.4371))
                path.addCurve(to: pt(19.5626, 11.9999), control1: pt(19.8667, 10.9361), control2: pt(19.5626, 11.4418))
                path.addCurve(to: pt(20.3392, 13.3608), control1: pt(19.5626, 12.558), control2: pt(19.8666, 13.0639))
                path.addCurve(to: pt(21.0153, 13.9164), control1: pt(20.6607, 13.5628), control2: pt(20.8679, 13.7243))
                path.addCurve(to: pt(21.4115, 15.395), control1: pt(21.3382, 14.3372), control2: pt(21.4807, 14.8691))
                path.addCurve(to: pt(20.6606, 16.9999), control1: pt(21.3595, 15.7894), control2: pt(21.1266, 16.1929))
                path.addCurve(to: pt(19.6461, 18.4527), control1: pt(20.1947, 17.807), control2: pt(19.9617, 18.2105))
                path.addCurve(to: pt(18.1675, 18.8488), control1: pt(19.2253, 18.7756), control2: pt(18.6934, 18.9181))
                path.addCurve(to: pt(17.3484, 18.5412), control1: pt(17.9275, 18.8172), control2: pt(17.6841, 18.7186))
                path.addCurve(to: pt(15.7815, 18.549), control1: pt(16.8549, 18.2804), control2: pt(16.2648, 18.2699))
                path.addCurve(to: pt(14.9914, 19.902), control1: pt(15.2982, 18.8281), control2: pt(15.0122, 19.3443))
                path.addCurve(to: pt(14.8482, 20.7654), control1: pt(14.9772, 20.2815), control2: pt(14.9409, 20.5417))
                path.addCurve(to: pt(13.7658, 21.8478), control1: pt(14.6452, 21.2554), control2: pt(14.2559, 21.6448))
                path.addCurve(to: pt(12.0005, 22), control1: pt(13.3983, 22), control2: pt(12.9324, 22))
                path.addCurve(to: pt(10.2351, 21.8478), control1: pt(11.0686, 22), control2: pt(10.6027, 22))
                path.addCurve(to: pt(9.15272, 20.7654), control1: pt(9.74505, 21.6448), control2: pt(9.35571, 21.2554))
                path.addCurve(to: pt(9.0096, 19.9021), control1: pt(9.06006, 20.5417), control2: pt(9.0238, 20.2815))
                path.addCurve(to: pt(8.21939, 18.549), control1: pt(8.98874, 19.3443), control2: pt(8.70273, 18.8281))
                path.addCurve(to: pt(6.65253, 18.5412), control1: pt(7.73605, 18.27), control2: pt(7.14596, 18.2804))
                path.addCurve(to: pt(5.83333, 18.8489), control1: pt(6.31681, 18.7186), control2: pt(6.07338, 18.8173))
                path.addCurve(to: pt(4.35475, 18.4527), control1: pt(5.30743, 18.9181), control2: pt(4.77557, 18.7756))
                path.addCurve(to: pt(3.34022, 17), control1: pt(4.03913, 18.2106), control2: pt(3.80616, 17.807))
                path.addCurve(to: pt(2.58938, 15.395), control1: pt(2.87428, 16.193), control2: pt(2.64131, 15.7894))
                path.addCurve(to: pt(2.98557, 13.9165), control1: pt(2.52015, 14.8691), control2: pt(2.66266, 14.3373))
                path.addCurve(to: pt(3.66167, 13.3608), control1: pt(3.13297, 13.7244), control2: pt(3.34013, 13.5629))
                path.addCurve(to: pt(4.43835, 12), control1: pt(4.13424, 13.0639), control2: pt(4.43832, 12.5581))
                path.addCurve(to: pt(3.66167, 10.639), control1: pt(4.43838, 11.4419), control2: pt(4.13429, 10.936))
                path.addCurve(to: pt(2.98566, 10.0835), control1: pt(3.34019, 10.437), control2: pt(3.13305, 10.2756))
                path.addCurve(to: pt(2.58948, 8.60491), control1: pt(2.66276, 9.66266), control2: pt(2.52025, 9.1308))
                path.addCurve(to: pt(3.34032, 6.99993), control1: pt(2.64141, 8.21048), control2: pt(2.87438, 7.80697))
                path.addCurve(to: pt(4.35485, 5.5472), control1: pt(3.80626, 6.1929), control2: pt(4.03923, 5.78938))
                path.addCurve(to: pt(5.83342, 5.15102), control1: pt(4.77567, 5.22429), control2: pt(5.30753, 5.08178))
                path.addCurve(to: pt(6.65268, 5.45876), control1: pt(6.07349, 5.18262), control2: pt(6.31693, 5.2813))
                path.addCurve(to: pt(8.21943, 5.45093), control1: pt(7.14608, 5.71954), control2: pt(7.73612, 5.72996))
                path.addCurve(to: pt(9.0096, 4.09799), control1: pt(8.70274, 5.17189), control2: pt(8.98875, 4.65568))
                path.addCurve(to: pt(9.15272, 3.23463), control1: pt(9.02379, 3.7185), control2: pt(9.06005, 3.45834))
                path.addCurve(to: pt(10.2351, 2.15224), control1: pt(9.35571, 2.74458), control2: pt(9.74505, 2.35523))
                path.addCurve(to: pt(12.0005, 2), control1: pt(10.6027, 2), control2: pt(11.0686, 2))
                path.closeSubpath()

            case .chartSquare:
                // Solar chart-square-linear
                path.addRoundedRect(in: CGRect(x: 2.5 * scale, y: 2.5 * scale, width: 19 * scale, height: 19 * scale), cornerSize: CGSize(width: 5 * scale, height: 5 * scale))
                path.move(to: CGPoint(x: 7.5 * scale, y: 17.5 * scale))
                path.addLine(to: CGPoint(x: 7.5 * scale, y: 9.5 * scale))
                path.move(to: CGPoint(x: 12 * scale, y: 17.5 * scale))
                path.addLine(to: CGPoint(x: 12 * scale, y: 6.5 * scale))
                path.move(to: CGPoint(x: 16.5 * scale, y: 17.5 * scale))
                path.addLine(to: CGPoint(x: 16.5 * scale, y: 13 * scale))
            }

            context.stroke(path, with: .color(color), style: StrokeStyle(lineWidth: lineWidth, lineCap: .round, lineJoin: .round))
        }
        .frame(width: size, height: size)
    }
}
