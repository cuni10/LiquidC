import SwiftUI

/// Barra superior fija protagonista en iOS 26 utilizando los modificadores nativos
/// `GlassEffectContainer`, `.glassEffect(.regular.interactive(), in: .capsule)` y `.buttonStyle(.glass)`.
/// Al flotar sobre el ScrollView, refracta a 120 Hz las casillas #ccff11 y las tarjetas al hacer scroll.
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
        GlassEffectContainer(spacing: 18) {
            HStack(spacing: 10) {
                // Marca LiquidC + Indicador #ccff11 + Acceso a Wallpaper/Cloud
                Button(action: onOpenSettings) {
                    HStack(spacing: 7) {
                        Circle()
                            .fill(Color.neonLime)
                            .frame(width: 8, height: 8)
                        Text("LiquidC")
                            .font(.system(size: 16, weight: .bold, design: .rounded))
                            .foregroundStyle(.white)
                    }
                    .padding(.horizontal, 14)
                    .padding(.vertical, 10)
                }
                .glassEffect(.regular.interactive(), in: .capsule)

                Spacer(minLength: 4)

                // Selector Rápido Hoy / Ayer (Corte lógico 04:00 AM)
                HStack(spacing: 4) {
                    Button {
                        withAnimation(.snappy(duration: 0.22)) {
                            store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
                        }
                    } label: {
                        Text("Hoy")
                            .font(.system(size: 13, weight: isTodaySelected ? .bold : .medium))
                            .foregroundStyle(isTodaySelected ? Color.neonLime : Color.white.opacity(0.75))
                            .padding(.horizontal, 12)
                            .padding(.vertical, 7)
                    }

                    Button {
                        withAnimation(.snappy(duration: 0.22)) {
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

                // Botón Protagonista '+' en Liquid Glass
                Button(action: onOpenNewActivity) {
                    Image(systemName: "plus")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundStyle(Color.neonLime)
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
