import SwiftUI

private enum StatsPeriod: String, CaseIterable, Sendable {
    case week = "Semana"
    case month = "Mes"
}

/// Vista de estadísticas por semana calendario (Lunes a Domingo) o mes calendario (Noviembre, Diciembre, ...).
struct StatsDashboardSectionView: View {
    @ObservedObject var store: FirestoreManager
    @State private var period: StatsPeriod = .week
    @State private var weekOffset: Int = 0
    @State private var monthOffset: Int = 0

    var body: some View {
        let stats = period == .week
            ? store.activityStatsForWeek(weekOffset: weekOffset)
            : store.activityStatsForMonth(monthOffset: monthOffset)
        let canGoNext = period == .week ? weekOffset < 0 : monthOffset < 0

        VStack(spacing: 16) {
            // Cabecera con selector Semana / Mes y navegación < >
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

                    if !stats.subtitle.isEmpty {
                        Text(stats.subtitle)
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundStyle(Color.onSurfaceVariant)
                    }
                }

                GlassEffectContainer(spacing: 6) {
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
                                    .font(.system(size: 13.5, weight: .semibold))
                                    .foregroundStyle(isSelected ? Color.neonLime : Color.onSurfaceVariant)
                                    .frame(maxWidth: .infinity)
                                    .frame(height: 34)
                                    .background(
                                        isSelected ? Color.surfaceContainerHigh : Color.white.opacity(0.001),
                                        in: Capsule()
                                    )
                                    .contentShape(Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(4)
                    .glassEffect(.regular.interactive(), in: .capsule)
                }

                HStack(spacing: 10) {
                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        withAnimation(.snappy(duration: 0.18)) {
                            if period == .week { weekOffset -= 1 } else { monthOffset -= 1 }
                        }
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundStyle(Color.onSurface)
                            .frame(width: 32, height: 32)
                            .background(Color.white.opacity(0.06), in: Circle())
                            .overlay(Circle().strokeBorder(Color.white.opacity(0.09), lineWidth: 1))
                    }
                    .buttonStyle(.plain)

                    Spacer()

                    Text(stats.title)
                        .font(.system(size: 14, weight: .bold))
                        .foregroundStyle(Color.onSurface)

                    Spacer()

                    Button {
                        guard canGoNext else { return }
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        withAnimation(.snappy(duration: 0.18)) {
                            if period == .week { weekOffset = min(0, weekOffset + 1) } else { monthOffset = min(0, monthOffset + 1) }
                        }
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundStyle(canGoNext ? Color.onSurface : Color.onSurfaceVariant.opacity(0.35))
                            .frame(width: 32, height: 32)
                            .background(Color.white.opacity(canGoNext ? 0.06 : 0.03), in: Circle())
                            .overlay(Circle().strokeBorder(Color.white.opacity(canGoNext ? 0.09 : 0.04), lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                    .disabled(!canGoNext)
                }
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
                kpiTile(title: "DÍAS ACTIVOS", value: "\(stats.activeDays)/\(stats.totalDays)", accent: false)
            }

            // Ranking con barras horizontales
            VStack(alignment: .leading, spacing: 12) {
                Text("ACTIVIDADES")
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

                                let totalSlots = max(stats.totalDays, item.count)
                                LazyVGrid(
                                    columns: [GridItem(.adaptive(minimum: 10, maximum: 12), spacing: 4)],
                                    alignment: .leading,
                                    spacing: 4
                                ) {
                                    ForEach(0..<totalSlots, id: \.self) { idx in
                                        let isFilled = idx < item.count
                                        RoundedRectangle(cornerRadius: 3, style: .continuous)
                                            .fill(isFilled ? Color.neonLime : Color.white.opacity(0.10))
                                            .overlay(
                                                RoundedRectangle(cornerRadius: 3, style: .continuous)
                                                    .strokeBorder(
                                                        isFilled ? Color.neonLime.opacity(0.55) : Color.white.opacity(0.07),
                                                        lineWidth: 0.8
                                                    )
                                            )
                                            .frame(width: 10, height: 10)
                                    }
                                }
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
