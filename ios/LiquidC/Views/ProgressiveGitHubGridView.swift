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
                HStack(spacing: 8) {
                    Circle()
                        .fill(store.isOnline ? Color.neonLime : Color.orange)
                        .frame(width: 8, height: 8)
                    Text(store.syncStatusText)
                        .font(.system(size: 11, weight: .medium).monospacedDigit())
                        .foregroundStyle(Color.onSurfaceVariant)
                }

                Spacer()

                HStack(spacing: 6) {
                    if store.activeCategoryFilterId != nil {
                        Button {
                            withAnimation(.snappy) {
                                store.toggleCategoryFilter(nil)
                            }
                        } label: {
                            SolarIcon(kind: .closeCircle, size: 15, color: .neonLime)
                                .frame(width: 32, height: 32)
                                .background(Color.white.opacity(0.06), in: Circle())
                                .overlay(Circle().stroke(Color.outlineVariantStroke, lineWidth: 1))
                        }
                    }

                    Button {
                        store.forceSyncNow()
                    } label: {
                        SolarIcon(kind: .refresh, size: 15, color: .onSurfaceVariant)
                            .frame(width: 32, height: 32)
                            .background(Color.white.opacity(0.06), in: Circle())
                            .overlay(Circle().stroke(Color.outlineVariantStroke, lineWidth: 1))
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
            RoundedRectangle(cornerRadius: 4, style: .continuous)
                .fill(neonCellColor(for: count, isFuture: isFuture))
                .frame(width: 16, height: 16)
                .overlay(
                    RoundedRectangle(cornerRadius: 4, style: .continuous)
                        .stroke(
                            isSelected ? Color.neonLime : Color.clear,
                            lineWidth: isSelected ? 1.5 : 0
                        )
                )
        }
        .buttonStyle(.plain)
        .disabled(isFuture)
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
