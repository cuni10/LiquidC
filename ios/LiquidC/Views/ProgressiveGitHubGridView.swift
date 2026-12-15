import SwiftUI

/// Activity Grid:
/// - Cabecera con solo el icono + título del panel ("ACTIVIDAD") a la izquierda,
///   y el punto verde o rojo según estado de sincronización a la derecha.
/// - Rellena con recuadros (mínimo 12 semanas), con opacidad progresiva:
///   semanas más lejanas apenas visibles (~0.20) hacia la izquierda,
///   subiendo progresivamente hasta 1.0 en la semana actual a la derecha.
/// - Solo la semana actual (columna derecha) muestra las iniciales L, M, X, J, V, S, D.
struct ProgressiveGitHubGridView: View {
    @ObservedObject var store: FirestoreManager
    let onInspectReadOnlyDay: (Date) -> Void

    private var weekColumns: [[Date]] {
        LogicalDateService.progressiveGridDates(
            firstUseDateISO: store.config.firstUseDate,
            rolloverHour: store.config.dayRolloverHour
        )
    }

    private func todayWeekdayName(from today: Date) -> String {
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "es_ES")
        fmt.dateFormat = "EEEE"
        let raw = fmt.string(from: today)
        guard let first = raw.first else { return raw }
        return String(first).uppercased() + raw.dropFirst()
    }

    var body: some View {
        let cols = weekColumns
        let today = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)

        VStack(alignment: .leading, spacing: 14) {
            HStack {
                HStack(spacing: 8) {
                    SolarIcon(kind: .chartSquare, size: 16, color: .onSurfaceVariant)
                    Text("ACTIVIDAD")
                        .font(.system(size: 12, weight: .bold))
                        .tracking(0.8)
                        .foregroundStyle(Color.onSurfaceVariant)
                }

                Spacer()

                HStack(spacing: 8) {
                    Text(todayWeekdayName(from: today))
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundStyle(Color.onSurfaceVariant)

                    Circle()
                        .fill(store.isOnline ? Color.neonLime : Color.red)
                        .frame(width: 9, height: 9)
                }
            }

            if cols.count <= 12 {
                // Rellena todo el ancho disponible con 12 columnas proporcionales (1:1)
                HStack(spacing: 4) {
                    ForEach(Array(cols.enumerated()), id: \.offset) { colIndex, week in
                        let colOpacity = weekOpacity(for: colIndex, total: cols.count)
                        let isCurrentWeek = colIndex == cols.count - 1
                        VStack(spacing: 4) {
                            ForEach(week, id: \.self) { date in
                                gridCell(
                                    for: date,
                                    today: today,
                                    columnOpacity: colOpacity,
                                    isCurrentWeek: isCurrentWeek,
                                    fillWidth: true
                                )
                            }
                        }
                        .frame(maxWidth: .infinity)
                    }
                }
                .padding(.vertical, 2)
            } else {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 4) {
                        ForEach(Array(cols.enumerated()), id: \.offset) { colIndex, week in
                            let colOpacity = weekOpacity(for: colIndex, total: cols.count)
                            let isCurrentWeek = colIndex == cols.count - 1
                            VStack(spacing: 4) {
                                ForEach(week, id: \.self) { date in
                                    gridCell(
                                        for: date,
                                        today: today,
                                        columnOpacity: colOpacity,
                                        isCurrentWeek: isCurrentWeek,
                                        fillWidth: false
                                    )
                                }
                            }
                        }
                    }
                    .padding(.vertical, 2)
                }
                .defaultScrollAnchor(.trailing)
            }
        }
        .padding(16)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .stroke(Color.outlineVariantStroke, lineWidth: 1)
        )
    }

    private func weekOpacity(for colIndex: Int, total: Int) -> Double {
        guard total > 1 else { return 1.0 }
        let t = Double(colIndex) / Double(total - 1)
        return 0.20 + 0.80 * pow(t, 1.35)
    }

    @ViewBuilder
    private func gridCell(for date: Date, today: Date, columnOpacity: Double, isCurrentWeek: Bool, fillWidth: Bool) -> some View {
        let isFuture = date > today
        let isToday = Calendar.current.isDate(date, inSameDayAs: today)
        let isSelected = Calendar.current.isDate(date, inSameDayAs: store.selectedDate)
        let count = isFuture ? 0 : store.completedCount(on: date)
        let effectiveOpacity = isSelected ? max(columnOpacity, 0.92) : columnOpacity

        Button {
            guard !isFuture else { return }
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            withAnimation(.snappy(duration: 0.16)) {
                store.selectedDate = date
            }
            if !LogicalDateService.isEditable(date, rolloverHour: store.config.dayRolloverHour) {
                onInspectReadOnlyDay(date)
            }
        } label: {
            ZStack {
                RoundedRectangle(cornerRadius: 5, style: .continuous)
                    .fill(neonCellColor(for: count, isFuture: isFuture))
                    .overlay(
                        RoundedRectangle(cornerRadius: 5, style: .continuous)
                            .stroke(
                                borderColor(isSelected: isSelected, isToday: isToday, isFuture: isFuture),
                                lineWidth: isSelected ? 1.5 : 0.8
                            )
                    )

                if isCurrentWeek {
                    Text(dayOfWeekLetter(for: date))
                        .font(.system(size: 9, weight: .bold))
                        .foregroundStyle(letterColor(for: count, isFuture: isFuture))
                }
            }
            .modifier(SquareCellFrameModifier(fillWidth: fillWidth))
            .opacity(effectiveOpacity)
        }
        .buttonStyle(.plain)
        .disabled(isFuture)
    }

    private func borderColor(isSelected: Bool, isToday: Bool, isFuture: Bool) -> Color {
        if isSelected {
            return Color.neonLime
        }
        if isToday {
            return Color.neonLime.opacity(0.55)
        }
        return Color.white.opacity(0.06)
    }

    private func dayOfWeekLetter(for date: Date) -> String {
        let weekday = Calendar.current.component(.weekday, from: date)
        switch weekday {
        case 2: return "L"
        case 3: return "M"
        case 4: return "X"
        case 5: return "J"
        case 6: return "V"
        case 7: return "S"
        case 1: return "D"
        default: return ""
        }
    }

    private func letterColor(for count: Int, isFuture: Bool) -> Color {
        if isFuture {
            return Color.onSurface.opacity(0.76)
        }
        if count >= 2 {
            return Color.liquidBlack.opacity(0.92)
        }
        if count == 1 {
            return Color.onSurface.opacity(0.94)
        }
        return Color.onSurfaceVariant.opacity(0.74)
    }

    private func neonCellColor(for count: Int, isFuture: Bool) -> Color {
        let emptyBase = Color(red: 44.0 / 255.0, green: 48.0 / 255.0, blue: 61.0 / 255.0) // #2C303D
        if isFuture {
            return emptyBase
        }
        switch count {
        case ...0:
            return emptyBase
        case 1:
            return Color.neonLime.opacity(0.35)
        case 2:
            return Color.neonLime.opacity(0.58)
        case 3:
            return Color.neonLime.opacity(0.80)
        default:
            return Color.neonLime
        }
    }
}

private struct SquareCellFrameModifier: ViewModifier {
    let fillWidth: Bool

    func body(content: Content) -> some View {
        if fillWidth {
            content
                .frame(maxWidth: .infinity)
                .aspectRatio(1, contentMode: .fit)
        } else {
            content
                .frame(width: 22, height: 22)
        }
    }
}
