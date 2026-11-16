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
                // Engranaje Solar (settings-linear): círculo central + 8 dientes radiales redondeados
                path.addEllipse(in: CGRect(x: 9 * scale, y: 9 * scale, width: 6 * scale, height: 6 * scale))
                path.addEllipse(in: CGRect(x: 4.5 * scale, y: 4.5 * scale, width: 15 * scale, height: 15 * scale))
                for angle in stride(from: 0.0, to: 360.0, by: 45.0) {
                    let rad = angle * .pi / 180.0
                    let x1 = 12.0 + cos(rad) * 7.5
                    let y1 = 12.0 + sin(rad) * 7.5
                    let x2 = 12.0 + cos(rad) * 9.8
                    let y2 = 12.0 + sin(rad) * 9.8
                    path.move(to: CGPoint(x: x1 * scale, y: y1 * scale))
                    path.addLine(to: CGPoint(x: x2 * scale, y: y2 * scale))
                }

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
