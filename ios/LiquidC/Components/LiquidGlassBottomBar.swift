import SwiftUI

/// Barra inferior nativa iOS 26 Liquid Glass oscura de alto contraste:
/// Fondo oscuro con íconos blanco nítido y verde neón de la app al seleccionar.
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
                        color: isAllSelected ? .neonLime : .white.opacity(0.92),
                        lineWidth: 1.85
                    )
                    .frame(width: buttonSize, height: buttonSize)
                    .background(
                        isAllSelected ? Color.neonLime.opacity(0.18) : Color.white.opacity(0.001),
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
                            color: isSelected ? .neonLime : .white.opacity(0.92),
                            lineWidth: 1.85
                        )
                        .frame(width: buttonSize, height: buttonSize)
                        .background(
                            isSelected ? Color.neonLime.opacity(0.18) : Color.white.opacity(0.001),
                            in: Circle()
                        )
                        .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(category.name)
                }

                Capsule()
                    .fill(Color.white.opacity(0.24))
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
                        color: isShowingStats ? .neonLime : .white.opacity(0.92),
                        lineWidth: 1.85
                    )
                    .frame(width: buttonSize, height: buttonSize)
                    .background(
                        isShowingStats ? Color.neonLime.opacity(0.18) : Color.white.opacity(0.001),
                        in: Circle()
                    )
                    .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Estadísticas")
            }
            .padding(.horizontal, capsuleHorizontalPadding)
            .padding(.vertical, capsuleVerticalPadding)
            .background(Color(red: 11.0 / 255.0, green: 13.0 / 255.0, blue: 18.0 / 255.0).opacity(0.76), in: Capsule())
            .glassEffect(.regular.tint(Color.black.opacity(0.62)).interactive(), in: .capsule)
            .overlay(
                Capsule().strokeBorder(
                    LinearGradient(
                        colors: [Color.white.opacity(0.20), Color.white.opacity(0.08), Color.neonLime.opacity(0.18)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    ),
                    lineWidth: 1
                )
            )
            .shadow(color: .black.opacity(0.55), radius: 18, y: 7)
            .opacity(isCompact ? 0.96 : 1.0)
            .padding(.horizontal, 16)
            .padding(.top, 4)
            .padding(.bottom, isCompact ? 1 : 4)
            .animation(.spring(response: 0.30, dampingFraction: 0.84), value: isCompact)
        }
    }
}
