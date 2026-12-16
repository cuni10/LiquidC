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
                        SolarIcon(kind: .settings, size: 20, color: .onSurfaceVariant, lineWidth: 1.85)
                            .frame(width: 46, height: 46)
                            .background(Color.white.opacity(0.001), in: Circle())
                            .contentShape(Circle())
                    }
                    .glassEffect(.regular.interactive(), in: .circle)

                    Spacer()

                    Button(action: onOpenNewActivity) {
                        SolarIcon(kind: .addCircle, size: 22, color: .neonLime, lineWidth: 1.95)
                            .frame(width: 46, height: 46)
                            .background(Color.white.opacity(0.001), in: Circle())
                            .contentShape(Circle())
                    }
                    .glassEffect(.regular.tint(Color.neonLime.opacity(0.22)).interactive(), in: .circle)
                }

                // Cápsula Hoy / Ayer centrada exactamente en el medio de la barra superior
                HStack(spacing: 4) {
                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        withAnimation(.snappy(duration: 0.18)) {
                            store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        HStack(spacing: 6) {
                            SolarIcon(kind: .calendar, size: 15, color: isTodaySelected ? .neonLime : .onSurfaceVariant)
                            Text("Hoy")
                                .font(.system(size: 13.5, weight: .semibold))
                                .foregroundStyle(isTodaySelected ? Color.neonLime : Color.onSurfaceVariant)
                        }
                        .padding(.horizontal, 16)
                        .frame(height: 38)
                        .background(
                            isTodaySelected ? Color.surfaceContainerHigh : Color.white.opacity(0.001),
                            in: Capsule()
                        )
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        withAnimation(.snappy(duration: 0.18)) {
                            store.selectedDate = LogicalDateService.logicalYesterday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        Text("Ayer")
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundStyle(isYesterdaySelected ? Color.neonLime : Color.onSurfaceVariant)
                            .padding(.horizontal, 16)
                            .frame(height: 38)
                            .background(
                                isYesterdaySelected ? Color.surfaceContainerHigh : Color.white.opacity(0.001),
                                in: Capsule()
                            )
                            .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                }
                .padding(4)
                .glassEffect(.regular.interactive(), in: .capsule)
            }
            .padding(.horizontal, 16)
            .padding(.top, 2)
            .padding(.bottom, 4)
        }
    }
}
