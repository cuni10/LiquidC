import SwiftUI

/// Activity Grid:
/// - Cabecera con solo el icono + título del panel ("ACTIVIDAD") a la izquierda,
///   y el punto verde o rojo según estado de sincronización a la derecha (sin botones de actualizar).
/// - Cada casilla de la grilla muestra el día de la semana (L, M, X, J, V, S, D).
struct ProgressiveGitHubGridView: View {
    @ObservedObject var store: FirestoreManager
    let onInspectReadOnlyDay: (Date) -> Void

    private var weekColumns: [[Date]] {
        LogicalDateService.progressiveGridDates(
            firstUseDateISO: store.config.firstUseDate,
            rolloverHour: store.config.dayRolloverHour
        )
    }

    var body: some View {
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

                Circle()
                    .fill(store.isOnline ? Color.neonLime : Color.red)
                    .frame(width: 9, height: 9)
            }

            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 5) {
                    ForEach(Array(weekColumns.enumerated()), id: \.offset) { _, week in
                        VStack(spacing: 5) {
                            ForEach(week, id: \.self) { date in
                                gridCell(for: date)
                            }
                        }
                    }
                }
                .padding(.vertical, 2)
            }
        }
        .padding(16)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .stroke(Color.outlineVariantStroke, lineWidth: 1)
        )
    }

    @ViewBuilder
    private func gridCell(for date: Date) -> some View {
        let today = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
        let isFuture = date > today
        let isSelected = Calendar.current.isDate(date, inSameDayAs: store.selectedDate)
        let count = isFuture ? 0 : store.completedCount(on: date)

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
                    .frame(width: 22, height: 22)
                    .overlay(
                        RoundedRectangle(cornerRadius: 5, style: .continuous)
                            .stroke(
                                isSelected ? Color.neonLime : Color.clear,
                                lineWidth: isSelected ? 1.5 : 0
                            )
                    )

                Text(dayOfWeekLetter(for: date))
                    .font(.system(size: 9, weight: .bold))
                    .foregroundStyle(letterColor(for: count, isFuture: isFuture))
            }
        }
        .buttonStyle(.plain)
        .disabled(isFuture)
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
            return Color.onSurfaceVariant.opacity(0.28)
        }
        if count >= 2 {
            return Color.liquidBlack.opacity(0.92)
        }
        if count == 1 {
            return Color.onSurface.opacity(0.92)
        }
        return Color.onSurfaceVariant.opacity(0.55)
    }

    private func neonCellColor(for count: Int, isFuture: Bool) -> Color {
        if isFuture {
            return Color.surfaceContainerHigh.opacity(0.45)
        }
        switch count {
        case ...0:
            return Color.surfaceContainerHigh
        case 1:
            return Color.neonLime.opacity(0.30)
        case 2:
            return Color.neonLime.opacity(0.55)
        case 3:
            return Color.neonLime.opacity(0.80)
        default:
            return Color.neonLime
        }
    }
}
