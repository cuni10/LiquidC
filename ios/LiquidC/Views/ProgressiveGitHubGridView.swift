import SwiftUI

/// Grilla de Actividad Progresiva estilo GitHub en #ccff11:
/// - Arranca mostrando un bloque compacto de 2 semanas (14 días) desde firstUseDate.
/// - Crece dinámicamente semana a semana hasta alcanzar los 365 días.
/// - Permite filtrar por categoría y tocar días pasados en modo solo lectura.
struct ProgressiveGitHubGridView: View {
    @ObservedObject var store: FirestoreManager
    let onInspectReadOnlyDay: (Date) -> Void

    private var weekColumns: [[Date]] {
        LogicalDateService.progressiveGridDates(
            firstUseDateISO: store.config.firstUseDate,
            rolloverHour: store.config.dayRolloverHour
        )
    }

    private var activeFilterCategoryName: String? {
        guard let id = store.activeCategoryFilterId else { return nil }
        return store.categories.first(where: { $0.id == id })?.name
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                VStack(alignment: .leading, spacing: 3) {
                    Text("CONSTANCIA PROGRESIVA")
                        .font(.system(size: 11, weight: .semibold))
                        .tracking(1.1)
                        .foregroundStyle(.white.opacity(0.58))

                    Text(statusSubtitle)
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundStyle(.white)
                }

                Spacer()

                if let filterName = activeFilterCategoryName {
                    Button {
                        withAnimation(.snappy) {
                            store.toggleCategoryFilter(nil)
                        }
                    } label: {
                        HStack(spacing: 4) {
                            Text(filterName)
                            Image(systemName: "xmark.circle.fill")
                        }
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(Color.neonLime)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 5)
                        .background(Color.neonLime.opacity(0.14), in: Capsule())
                        .overlay(Capsule().stroke(Color.neonLime.opacity(0.45), lineWidth: 1))
                    }
                }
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

            HStack {
                Text(store.syncStatusText)
                    .font(.system(size: 11))
                    .foregroundStyle(.white.opacity(0.48))

                Spacer()

                HStack(spacing: 4) {
                    Text("Menos")
                        .font(.system(size: 10))
                        .foregroundStyle(.white.opacity(0.45))
                    ForEach([0, 1, 2, 3, 4], id: \.self) { level in
                        RoundedRectangle(cornerRadius: 3)
                            .fill(neonCellColor(for: level, isFuture: false))
                            .frame(width: 10, height: 10)
                    }
                    Text("Más")
                        .font(.system(size: 10))
                        .foregroundStyle(.white.opacity(0.45))
                }
            }
        }
        .padding(18)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 20, style: .continuous)
                .stroke(Color.white.opacity(0.09), lineWidth: 1)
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
            withAnimation(.snappy(duration: 0.18)) {
                store.selectedDate = date
            }
            if !LogicalDateService.isEditable(date, rolloverHour: store.config.dayRolloverHour) {
                onInspectReadOnlyDay(date)
            }
        } label: {
            RoundedRectangle(cornerRadius: 4, style: .continuous)
                .fill(neonCellColor(for: count, isFuture: isFuture))
                .frame(width: 16, height: 16)
                .overlay(
                    RoundedRectangle(cornerRadius: 4, style: .continuous)
                        .stroke(
                            isSelected ? Color.neonLime : Color.white.opacity(isFuture ? 0.03 : 0.08),
                            lineWidth: isSelected ? 1.5 : 0.8
                        )
                )
        }
        .buttonStyle(.plain)
        .disabled(isFuture)
    }

    private func neonCellColor(for count: Int, isFuture: Bool) -> Color {
        if isFuture {
            return Color.white.opacity(0.03)
        }
        switch count {
        case ...0:
            return Color(red: 20.0 / 255.0, green: 20.0 / 255.0, blue: 26.0 / 255.0)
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

    private var statusSubtitle: String {
        let iso = LogicalDateService.isoDateString(from: store.selectedDate)
        if store.isSelectedDateEditable {
            return "Fecha activa: \(iso) · Editable (Corte 04:00 AM)"
        }
        return "Historial: \(iso) · Solo lectura"
    }
}
