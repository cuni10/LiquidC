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
                        SolarIcon(kind: .settings, size: 18, color: .neonLime.opacity(0.88), lineWidth: 1.8)
                            .frame(width: 40, height: 40)
                    }
                    .buttonStyle(.plain)
                    .glassEffect(.regular.tint(Color.neonLime.opacity(0.11)).interactive(), in: .circle)
                    .overlay(
                        Circle().strokeBorder(Color.neonLime.opacity(0.26), lineWidth: 0.9)
                    )
                    .shadow(color: .black.opacity(0.34), radius: 10, y: 4)

                    Spacer()

                    Button(action: onOpenNewActivity) {
                        SolarIcon(kind: .addCircle, size: 20, color: .neonLime, lineWidth: 1.95)
                            .frame(width: 40, height: 40)
                    }
                    .buttonStyle(.plain)
                    .glassEffect(.regular.tint(Color.neonLime.opacity(0.24)).interactive(), in: .circle)
                    .overlay(
                        Circle().strokeBorder(
                            LinearGradient(
                                colors: [Color.neonLime.opacity(0.55), Color.neonLime.opacity(0.20)],
                                startPoint: .topLeading,
                                endPoint: .bottomTrailing
                            ),
                            lineWidth: 1
                        )
                    )
                    .shadow(color: .black.opacity(0.38), radius: 10, y: 4)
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
                            isTodaySelected ? Color.neonLime.opacity(0.18) : Color.clear,
                            in: Capsule()
                        )
                    }
                    .buttonStyle(.plain)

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
                                isYesterdaySelected ? Color.neonLime.opacity(0.18) : Color.clear,
                                in: Capsule()
                            )
                    }
                    .buttonStyle(.plain)
                }
                .padding(4)
                .glassEffect(.regular.tint(Color.neonLime.opacity(0.11)).interactive(), in: .capsule)
                .overlay(
                    Capsule().strokeBorder(
                        LinearGradient(
                            colors: [Color.neonLime.opacity(0.32), Color.white.opacity(0.12), Color.neonLime.opacity(0.20)],
                            startPoint: .topLeading,
                            endPoint: .bottomTrailing
                        ),
                        lineWidth: 0.95
                    )
                )
                .shadow(color: .black.opacity(0.34), radius: 10, y: 4)
            }
            .padding(.horizontal, 16)
            .padding(.top, 2)
            .padding(.bottom, 4)
        }
    }
}
