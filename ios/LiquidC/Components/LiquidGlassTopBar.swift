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
        GlassEffectContainer(spacing: 14) {
            ZStack {
                HStack {
                    Button(action: onOpenSettings) {
                        SolarIcon(kind: .settings, size: 18, color: .onSurfaceVariant, lineWidth: 1.8)
                            .frame(width: 40, height: 40)
                    }
                    .glassEffect(.regular.interactive(), in: .circle)

                    Spacer()

                    Button(action: onOpenNewActivity) {
                        SolarIcon(kind: .addCircle, size: 20, color: .neonLime, lineWidth: 1.9)
                            .frame(width: 40, height: 40)
                    }
                    .buttonStyle(.glass)
                }

                // Cápsula Hoy / Ayer centrada exactamente en el medio de la barra superior
                HStack(spacing: 4) {
                    Button {
                        withAnimation(.snappy(duration: 0.18)) {
                            store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        HStack(spacing: 6) {
                            SolarIcon(kind: .calendar, size: 14, color: isTodaySelected ? .neonLime : .onSurfaceVariant)
                            Text("Hoy")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundStyle(isTodaySelected ? Color.neonLime : Color.onSurfaceVariant)
                        }
                        .padding(.horizontal, 14)
                        .frame(height: 32)
                        .background(
                            isTodaySelected ? Color.surfaceContainerHigh : Color.clear,
                            in: Capsule()
                        )
                    }

                    Button {
                        withAnimation(.snappy(duration: 0.18)) {
                            store.selectedDate = LogicalDateService.logicalYesterday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        Text("Ayer")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(isYesterdaySelected ? Color.neonLime : Color.onSurfaceVariant)
                            .padding(.horizontal, 14)
                            .frame(height: 32)
                            .background(
                                isYesterdaySelected ? Color.surfaceContainerHigh : Color.clear,
                                in: Capsule()
                            )
                    }
                }
                .padding(4)
                .glassEffect(.regular.interactive(), in: .capsule)
            }
            .padding(.horizontal, 16)
            .padding(.top, 8)
            .padding(.bottom, 6)
        }
    }
}
