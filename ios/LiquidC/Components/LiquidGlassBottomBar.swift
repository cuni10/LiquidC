import SwiftUI

/// Barra inferior nativa iOS 26 Liquid Glass equivalente al riel lateral de Windows:
/// Contiene Todo, las categorías habilitadas (filtrables) y el acceso a Archivadas.
struct LiquidGlassBottomBar: View {
    @ObservedObject var store: FirestoreManager
    let onOpenArchived: () -> Void

    var body: some View {
        GlassEffectContainer(spacing: 12) {
            HStack(spacing: 6) {
                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        store.toggleCategoryFilter(nil)
                    }
                } label: {
                    let isAllSelected = store.activeCategoryFilterId == nil
                    SolarIcon(
                        kind: .widget,
                        size: 18,
                        color: isAllSelected ? .neonLime : .onSurfaceVariant,
                        lineWidth: 1.75
                    )
                    .frame(width: 40, height: 40)
                    .background(
                        isAllSelected ? Color.neonLime.opacity(0.16) : Color.clear,
                        in: Circle()
                    )
                }
                .accessibilityLabel("Todas")

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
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
                                    size: 18,
                                    color: isSelected ? .neonLime : .onSurfaceVariant,
                                    lineWidth: 1.75
                                )
                                .frame(width: 40, height: 40)
                                .background(
                                    isSelected ? Color.neonLime.opacity(0.16) : Color.clear,
                                    in: Circle()
                                )
                            }
                            .accessibilityLabel(category.name)
                        }
                    }
                }
                .fixedSize(horizontal: store.bottomBarCategories.count <= 4, vertical: true)

                Rectangle()
                    .fill(Color.white.opacity(0.12))
                    .frame(width: 1, height: 22)
                    .padding(.horizontal, 2)

                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    onOpenArchived()
                } label: {
                    SolarIcon(
                        kind: .archive,
                        size: 18,
                        color: .onSurfaceVariant,
                        lineWidth: 1.75
                    )
                    .frame(width: 40, height: 40)
                }
                .accessibilityLabel("Archivadas")
            }
            .padding(5)
            .glassEffect(.regular.interactive(), in: .capsule)
            .padding(.horizontal, 16)
            .padding(.bottom, 6)
        }
    }
}
