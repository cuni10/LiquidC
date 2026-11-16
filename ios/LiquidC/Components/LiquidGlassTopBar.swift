import SwiftUI

struct LiquidGlassTopBar: View {
    @ObservedObject var store: FirestoreManager
    let onOpenNewActivity: () -> Void
    let onOpenSettings: () -> Void

    private var isTodaySelected: Bool {
        Calendar.current.isDate(store.selectedDate, inSameDayAs: LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour))
    }

    private var isYesterdaySelected: Bool {
        Calendar.current.isDate(store.selectedDate, inSameDayAs: LogicalDateService.logicalYesterday(rolloverHour: store.config.dayRolloverHour))
    }

    var body: some View {
        GlassEffectContainer(spacing: 16) {
            HStack(spacing: 10) {
                Button(action: onOpenSettings) {
                    HStack(spacing: 8) {
                        Circle()
                            .fill(store.isOnline ? Color.neonLime : Color.orange)
                            .frame(width: 7, height: 7)
                        SolarIcon(kind: .gallery, size: 15, color: .white.opacity(0.9))
                    }
                    .padding(.horizontal, 13)
                    .padding(.vertical, 10)
                }
                .glassEffect(.regular.interactive(), in: .capsule)

                Spacer(minLength: 4)

                HStack(spacing: 4) {
                    Button {
                        withAnimation(.snappy(duration: 0.2)) {
                            store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        HStack(spacing: 5) {
                            SolarIcon(kind: .calendar, size: 13, color: isTodaySelected ? .neonLime : .white.opacity(0.7))
                            Text("Hoy")
                                .font(.system(size: 13, weight: isTodaySelected ? .bold : .medium))
                                .foregroundStyle(isTodaySelected ? Color.neonLime : Color.white.opacity(0.75))
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 7)
                    }

                    Button {
                        withAnimation(.snappy(duration: 0.2)) {
                            store.selectedDate = LogicalDateService.logicalYesterday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        Text("Ayer")
                            .font(.system(size: 13, weight: isYesterdaySelected ? .bold : .medium))
                            .foregroundStyle(isYesterdaySelected ? Color.neonLime : Color.white.opacity(0.75))
                            .padding(.horizontal, 12)
                            .padding(.vertical, 7)
                    }
                }
                .padding(3)
                .glassEffect(.regular.interactive(), in: .capsule)

                Button(action: onOpenNewActivity) {
                    SolarIcon(kind: .addCircle, size: 18, color: .neonLime, lineWidth: 1.9)
                        .frame(width: 38, height: 38)
                }
                .buttonStyle(.glass)
            }
            .padding(.horizontal, 16)
            .padding(.top, 8)
            .padding(.bottom, 6)
        }
    }
}
