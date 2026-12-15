import SwiftUI

private enum StatsPeriod: String, CaseIterable, Sendable {
    case week = "Semana"
    case month = "Mes"

    var daysCount: Int {
        self == .week ? 7 : 30
    }

    var subtitle: String {
        self == .week ? "Últimos 7 días" : "Últimos 30 días"
    }
}

/// Vista de estadísticas semanales y mensuales con ranking de actividades y barras proporcionales.
struct StatsDashboardSectionView: View {
    @ObservedObject var store: FirestoreManager
    @State private var period: StatsPeriod = .week

    var body: some View {
        let stats = store.activityStats(days: period.daysCount)

        VStack(spacing: 16) {
            // Cabecera con selector Semana / Mes
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    HStack(spacing: 8) {
                        SolarIcon(kind: .chartSquare, size: 16, color: .neonLime)
                        Text("ESTADÍSTICAS")
                            .font(.system(size: 12, weight: .bold))
                            .tracking(0.8)
                            .foregroundStyle(Color.onSurfaceVariant)
                    }

                    Spacer()

                    Text(period.subtitle)
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundStyle(Color.onSurfaceVariant)
                }

                HStack(spacing: 6) {
                    ForEach(StatsPeriod.allCases, id: \.self) { option in
                        let isSelected = period == option
                        Button {
                            UIImpactFeedbackGenerator(style: .light).impactOccurred()
                            withAnimation(.snappy(duration: 0.2)) {
                                period = option
                            }
                        } label: {
                            Text(option.rawValue)
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundStyle(isSelected ? Color.liquidBlack : Color.onSurfaceVariant)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 8)
                                .background(
                                    isSelected ? Color.neonLime : Color.clear,
                                    in: Capsule()
                                )
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(4)
                .background(Color.white.opacity(0.05), in: Capsule())
                .overlay(Capsule().strokeBorder(Color.white.opacity(0.08), lineWidth: 1))
            }
            .padding(16)
            .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 24, style: .continuous)
                    .stroke(Color.outlineVariantStroke, lineWidth: 1)
            )

            // KPIs
            HStack(spacing: 10) {
                kpiTile(title: "COMPLETADAS", value: "\(stats.totalCompletions)", accent: true)
                kpiTile(title: "DÍAS ACTIVOS", value: "\(stats.activeDays)/\(period.daysCount)", accent: false)
                kpiTile(title: "TOP", value: stats.topName, accent: false)
            }

            // Ranking con barras horizontales
            VStack(alignment: .leading, spacing: 12) {
                Text("ACTIVIDADES MÁS REALIZADAS")
                    .font(.system(size: 11, weight: .bold))
                    .tracking(0.9)
                    .foregroundStyle(Color.onSurfaceVariant)
                    .padding(.horizontal, 2)

                if stats.items.isEmpty || stats.totalCompletions == 0 {
                    Text("Todavía no hay completaciones registradas en este período.")
                        .font(.system(size: 13))
                        .foregroundStyle(Color.onSurfaceVariant)
                        .padding(.vertical, 8)
                } else {
                    VStack(spacing: 10) {
                        ForEach(stats.items) { item in
                            VStack(alignment: .leading, spacing: 8) {
                                HStack(spacing: 10) {
                                    SolarIcon(
                                        kind: item.iconKind,
                                        size: 15,
                                        color: item.count > 0 ? .neonLime : .onSurfaceVariant,
                                        lineWidth: 1.75
                                    )
                                    .frame(width: 30, height: 30)
                                    .background(
                                        item.count > 0 ? Color.neonLime.opacity(0.14) : Color.white.opacity(0.05),
                                        in: Circle()
                                    )

                                    VStack(alignment: .leading, spacing: 1) {
                                        Text(item.name)
                                            .font(.system(size: 14, weight: .semibold))
                                            .foregroundStyle(Color.onSurface)
                                            .lineLimit(1)
                                        Text(item.categoryName)
                                            .font(.system(size: 11))
                                            .foregroundStyle(Color.onSurfaceVariant)
                                            .lineLimit(1)
                                    }

                                    Spacer()

                                    Text(item.count == 1 ? "1 vez" : "\(item.count) veces")
                                        .font(.system(size: 12, weight: .bold, design: .rounded))
                                        .foregroundStyle(item.count > 0 ? Color.neonLime : Color.onSurfaceVariant)
                                        .padding(.horizontal, 9)
                                        .padding(.vertical, 4)
                                        .background(
                                            item.count > 0 ? Color.neonLime.opacity(0.14) : Color.white.opacity(0.05),
                                            in: Capsule()
                                        )
                                }

                                GeometryReader { geo in
                                    ZStack(alignment: .leading) {
                                        Capsule()
                                            .fill(Color.white.opacity(0.08))
                                            .frame(height: 6)

                                        if item.ratio > 0 {
                                            Capsule()
                                                .fill(Color.neonLime)
                                                .frame(width: max(8, geo.size.width * item.ratio), height: 6)
                                        }
                                    }
                                }
                                .frame(height: 6)
                            }
                            .padding(12)
                            .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                            .overlay(
                                RoundedRectangle(cornerRadius: 14, style: .continuous)
                                    .strokeBorder(Color.white.opacity(0.06), lineWidth: 1)
                            )
                        }
                    }
                }
            }
            .padding(16)
            .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 24, style: .continuous)
                    .stroke(Color.outlineVariantStroke, lineWidth: 1)
            )
        }
    }

    private func kpiTile(title: String, value: String, accent: Bool) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title)
                .font(.system(size: 9.5, weight: .bold))
                .tracking(0.6)
                .foregroundStyle(Color.onSurfaceVariant)
                .lineLimit(1)
            Text(value)
                .font(.system(size: 17, weight: .bold, design: .rounded))
                .foregroundStyle(accent ? Color.neonLime : Color.onSurface)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 12)
        .padding(.vertical, 12)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .stroke(Color.outlineVariantStroke, lineWidth: 1)
        )
    }
}
