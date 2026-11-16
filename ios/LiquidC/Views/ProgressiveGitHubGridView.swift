import SwiftUI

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
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                HStack(spacing: 7) {
                    Circle()
                        .fill(store.isOnline ? Color.neonLime : Color.orange)
                        .frame(width: 6, height: 6)
                    Text(store.syncStatusText)
                        .font(.system(size: 11, weight: .medium))
                        .foregroundStyle(.white.opacity(0.6))
                }

                Spacer()

                if store.activeCategoryFilterId != nil {
                    Button {
                        withAnimation(.snappy) {
                            store.toggleCategoryFilter(nil)
                        }
                    } label: {
                        SolarIcon(kind: .closeCircle, size: 15, color: .neonLime)
                    }
                }

                Button {
                    store.forceSyncNow()
                } label: {
                    SolarIcon(kind: .refresh, size: 14, color: .white.opacity(0.65))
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
        }
        .padding(16)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 20, style: .continuous)
                .stroke(Color.white.opacity(0.08), lineWidth: 1)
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
            RoundedRectangle(cornerRadius: 4, style: .continuous)
                .fill(neonCellColor(for: count, isFuture: isFuture))
                .frame(width: 16, height: 16)
                .overlay(
                    RoundedRectangle(cornerRadius: 4, style: .continuous)
                        .stroke(
                            isSelected ? Color.neonLime : Color.white.opacity(isFuture ? 0.03 : 0.07),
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
}
