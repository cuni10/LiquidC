import SwiftUI

/// Barra inferior nativa iOS 26 Liquid Glass:
/// Se contrae suavemente al hacer scroll hacia abajo y se expande al subir (estilo Instagram).
struct LiquidGlassBottomBar: View {
    @ObservedObject var store: FirestoreManager
    var isCompact: Bool = false

    private var buttonSize: CGFloat { isCompact ? 34 : 46 }
    private var iconSize: CGFloat { isCompact ? 15.5 : 20 }
    private var itemSpacing: CGFloat { isCompact ? 5 : 8 }
    private var capsulePadding: CGFloat { isCompact ? 4 : 6 }

    var body: some View {
        GlassEffectContainer(spacing: 12) {
            HStack(spacing: itemSpacing) {
                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        store.toggleCategoryFilter(nil)
                    }
                } label: {
                    let isAllSelected = store.activeCategoryFilterId == nil
                    SolarIcon(
                        kind: .widget,
                        size: iconSize,
                        color: isAllSelected ? .neonLime : .onSurfaceVariant,
                        lineWidth: 1.8
                    )
                    .frame(width: buttonSize, height: buttonSize)
                    .background(
                        isAllSelected ? Color.neonLime.opacity(0.16) : Color.clear,
                        in: Circle()
                    )
                }
                .accessibilityLabel("Todas")

                if !store.bottomBarCategories.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: itemSpacing) {
                            ForEach(store.bottomBarCategories) { category in
                                let isSelected = store.activeCategoryFilterId == category.id
                                Button {
                                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                    withAnimation(.snappy(duration: 0.2)) {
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
                                        isSelected ? Color.neonLime.opacity(0.16) : Color.clear,
                                        in: Circle()
                                    )
                                }
                                .accessibilityLabel(category.name)
                            }
                        }
                    }
                    .fixedSize(horizontal: store.bottomBarCategories.count <= 5, vertical: true)
                }
            }
            .padding(capsulePadding)
            .glassEffect(.regular.interactive(), in: .capsule)
            .opacity(isCompact ? 0.90 : 1.0)
            .padding(.horizontal, 16)
            .padding(.top, 4)
            .padding(.bottom, isCompact ? 1 : 4)
            .animation(.spring(response: 0.32, dampingFraction: 0.82), value: isCompact)
        }
    }
}
