import SwiftUI

/// Barra inferior nativa iOS 26 Liquid Glass:
/// Contiene Todo y las categorías habilitadas (solo el menú principal, sin Archivadas).
struct LiquidGlassBottomBar: View {
    @ObservedObject var store: FirestoreManager

    var body: some View {
        GlassEffectContainer(spacing: 12) {
            HStack(spacing: 8) {
                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        store.toggleCategoryFilter(nil)
                    }
                } label: {
                    let isAllSelected = store.activeCategoryFilterId == nil
                    SolarIcon(
                        kind: .widget,
                        size: 20,
                        color: isAllSelected ? .neonLime : .onSurfaceVariant,
                        lineWidth: 1.8
                    )
                    .frame(width: 46, height: 46)
                    .background(
                        isAllSelected ? Color.neonLime.opacity(0.16) : Color.clear,
                        in: Circle()
                    )
                }
                .accessibilityLabel("Todas")

                if !store.bottomBarCategories.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 8) {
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
                                        size: 20,
                                        color: isSelected ? .neonLime : .onSurfaceVariant,
                                        lineWidth: 1.8
                                    )
                                    .frame(width: 46, height: 46)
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
            .padding(6)
            .glassEffect(.regular.interactive(), in: .capsule)
            .padding(.horizontal, 16)
            .padding(.top, 4)
            .padding(.bottom, 0)
        }
    }
}
