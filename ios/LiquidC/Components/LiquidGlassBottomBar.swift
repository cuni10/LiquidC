import SwiftUI

/// Barra inferior nativa iOS 26 Liquid Glass estilo Instagram:
/// Máximo 5 íconos bien espaciados (`Todas` + hasta 3 categorías + `Estadísticas`),
/// con tinte sutil del color de la app para diferenciarse del fondo.
struct LiquidGlassBottomBar: View {
    @ObservedObject var store: FirestoreManager
    @Binding var isShowingStats: Bool
    var isCompact: Bool = false

    private var buttonSize: CGFloat { isCompact ? 34 : 44 }
    private var iconSize: CGFloat { isCompact ? 15.5 : 19.5 }
    private var itemSpacing: CGFloat { isCompact ? 10 : 14 }
    private var capsuleHorizontalPadding: CGFloat { isCompact ? 10 : 12 }
    private var capsuleVerticalPadding: CGFloat { isCompact ? 4 : 6 }

    var body: some View {
        GlassEffectContainer(spacing: 12) {
            HStack(spacing: itemSpacing) {
                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        isShowingStats = false
                        store.toggleCategoryFilter(nil)
                    }
                } label: {
                    let isAllSelected = !isShowingStats && store.activeCategoryFilterId == nil
                    SolarIcon(
                        kind: .widget,
                        size: iconSize,
                        color: isAllSelected ? .neonLime : .onSurfaceVariant,
                        lineWidth: 1.8
                    )
                    .frame(width: buttonSize, height: buttonSize)
                    .background(
                        isAllSelected ? Color.neonLime.opacity(0.20) : Color.white.opacity(0.001),
                        in: Circle()
                    )
                    .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Todas")

                ForEach(store.bottomBarCategories) { category in
                    let isSelected = !isShowingStats && store.activeCategoryFilterId == category.id
                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        withAnimation(.snappy(duration: 0.2)) {
                            isShowingStats = false
                            store.toggleCategoryFilter(category.id)
                        }
                    } label: {
                        SolarIcon(
                            kind: SolarIconKind.forCategory(category),
                            size: iconSize,
                            color: isSelected ? .neonLime : .onSurfaceVariant,
                            lineWidth: 1.8
                        )
                        .frame(width: buttonSize, height: buttonSize)
                        .background(
                            isSelected ? Color.neonLime.opacity(0.20) : Color.white.opacity(0.001),
                            in: Circle()
                        )
                        .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(category.name)
                }

                Capsule()
                    .fill(Color.white.opacity(0.22))
                    .frame(width: 1.5, height: isCompact ? 16 : 22)

                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        isShowingStats.toggle()
                    }
                } label: {
                    SolarIcon(
                        kind: .chartSquare,
                        size: iconSize,
                        color: isShowingStats ? .neonLime : .onSurfaceVariant,
                        lineWidth: 1.8
                    )
                    .frame(width: buttonSize, height: buttonSize)
                    .background(
                        isShowingStats ? Color.neonLime.opacity(0.20) : Color.white.opacity(0.001),
                        in: Circle()
                    )
                    .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Estadísticas")
            }
            .padding(.horizontal, capsuleHorizontalPadding)
            .padding(.vertical, capsuleVerticalPadding)
            .background(Color.liquidDeepSurface.opacity(0.36), in: Capsule())
            .glassEffect(.regular.tint(Color.neonLime.opacity(0.14)).interactive(), in: .capsule)
            .overlay(
                Capsule().strokeBorder(
                    LinearGradient(
                        colors: [Color.neonLime.opacity(0.40), Color.white.opacity(0.14), Color.neonLime.opacity(0.24)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    ),
                    lineWidth: 1
                )
            )
            .shadow(color: .black.opacity(0.46), radius: 16, y: 6)
            .opacity(isCompact ? 0.94 : 1.0)
            .padding(.horizontal, 16)
            .padding(.top, 4)
            .padding(.bottom, isCompact ? 1 : 4)
            .animation(.spring(response: 0.32, dampingFraction: 0.82), value: isCompact)
        }
    }
}
