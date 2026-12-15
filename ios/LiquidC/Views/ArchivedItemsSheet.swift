import SwiftUI

private enum ArchiveDeleteTarget: Identifiable, Sendable {
    case category(id: String, name: String)
    case activity(id: String, name: String)

    var id: String {
        switch self {
        case .category(let id, _): return "cat_\(id)"
        case .activity(let id, _): return "act_\(id)"
        }
    }

    var warningMessage: String {
        switch self {
        case .category(_, let name):
            return "Se eliminará permanentemente \"\(name)\", sus actividades y todo su recuento e historial de la nube. Esta acción no se puede deshacer."
        case .activity(_, let name):
            return "Se eliminará permanentemente \"\(name)\" y todo su recuento e historial de la nube. Esta acción no se puede deshacer."
        }
    }
}

/// Hoja Liquid Glass para ver categorías y actividades archivadas, restaurarlas o borrarlas permanentemente.
struct ArchivedItemsSheet: View {
    @ObservedObject var store: FirestoreManager
    @Environment(\.dismiss) private var dismiss

    @State private var deleteTarget: ArchiveDeleteTarget? = nil

    var body: some View {
        NavigationStack {
            ZStack {
                Color.liquidBlack.ignoresSafeArea()

                RadialGradient(
                    colors: [Color.neonLime.opacity(0.08), Color.liquidDeepSurface.opacity(0.55), Color.liquidBlack],
                    center: .topTrailing,
                    startRadius: 16,
                    endRadius: 440
                )
                .ignoresSafeArea()

                ScrollView(.vertical, showsIndicators: false) {
                    GlassEffectContainer(spacing: 16) {
                        VStack(spacing: 16) {
                            archivedCard(title: "CATEGORÍAS ARCHIVADAS") {
                                if store.archivedCategories.isEmpty {
                                    Text("No hay categorías archivadas.")
                                        .font(.system(size: 13))
                                        .foregroundStyle(Color.onSurfaceVariant)
                                        .padding(.vertical, 4)
                                } else {
                                    VStack(spacing: 10) {
                                        ForEach(store.archivedCategories) { cat in
                                            archivedRow(
                                                title: cat.name,
                                                subtitle: "Categoría archivada",
                                                onRestore: {
                                                    store.setCategoryArchived(cat.id, isArchived: false)
                                                },
                                                onDelete: {
                                                    deleteTarget = .category(id: cat.id, name: cat.name)
                                                }
                                            )
                                        }
                                    }
                                }
                            }

                            archivedCard(title: "ACTIVIDADES ARCHIVADAS") {
                                if store.archivedActivities.isEmpty {
                                    Text("No hay actividades archivadas.")
                                        .font(.system(size: 13))
                                        .foregroundStyle(Color.onSurfaceVariant)
                                        .padding(.vertical, 4)
                                } else {
                                    VStack(spacing: 10) {
                                        ForEach(store.archivedActivities) { act in
                                            let catName = store.categories.first(where: { $0.id == act.categoryId })?.name ?? "Sin categoría"
                                            archivedRow(
                                                title: act.name,
                                                subtitle: catName,
                                                onRestore: {
                                                    store.setActivityArchived(act.id, isArchived: false)
                                                },
                                                onDelete: {
                                                    deleteTarget = .activity(id: act.id, name: act.name)
                                                }
                                            )
                                        }
                                    }
                                }
                            }
                        }
                        .padding(.horizontal, 16)
                        .padding(.vertical, 14)
                    }
                }
            }
            .navigationTitle("Archivados")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Listo") { dismiss() }
                        .fontWeight(.semibold)
                        .foregroundStyle(Color.neonLime)
                }
            }
            .alert(
                "Eliminar permanentemente",
                isPresented: Binding(
                    get: { deleteTarget != nil },
                    set: { if !$0 { deleteTarget = nil } }
                ),
                presenting: deleteTarget
            ) { target in
                Button("Eliminar todo", role: .destructive) {
                    switch target {
                    case .category(let id, _):
                        store.permanentlyDeleteCategory(id)
                    case .activity(let id, _):
                        store.permanentlyDeleteActivity(id)
                    }
                    deleteTarget = nil
                }
                Button("Cancelar", role: .cancel) {
                    deleteTarget = nil
                }
            } message: { target in
                Text(target.warningMessage)
            }
        }
        .preferredColorScheme(.dark)
    }

    @ViewBuilder
    private func archivedRow(
        title: String,
        subtitle: String,
        onRestore: @escaping () -> Void,
        onDelete: @escaping () -> Void
    ) -> some View {
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundStyle(Color.onSurface)
                    .lineLimit(1)
                Text(subtitle)
                    .font(.system(size: 11.5))
                    .foregroundStyle(Color.onSurfaceVariant)
                    .lineLimit(1)
            }

            Spacer(minLength: 8)

            Button {
                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                onRestore()
            } label: {
                Text("Restaurar")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(Color.neonLime)
                    .padding(.horizontal, 11)
                    .padding(.vertical, 6)
                    .background(Color.neonLime.opacity(0.14), in: Capsule())
                    .overlay(Capsule().strokeBorder(Color.neonLime.opacity(0.42), lineWidth: 1))
            }
            .buttonStyle(.plain)

            Button {
                UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                onDelete()
            } label: {
                Image(systemName: "trash")
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundStyle(Color.red)
                    .frame(width: 30, height: 30)
                    .background(Color.red.opacity(0.14), in: Circle())
                    .overlay(Circle().strokeBorder(Color.red.opacity(0.28), lineWidth: 1))
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Eliminar \(title)")
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
        .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14))
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(Color.white.opacity(0.07), lineWidth: 1)
        )
    }

    @ViewBuilder
    private func archivedCard<Content: View>(
        title: String,
        @ViewBuilder content: () -> Content
    ) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(title)
                .font(.system(size: 11, weight: .bold))
                .tracking(1.1)
                .foregroundStyle(Color.onSurfaceVariant)
                .padding(.horizontal, 4)

            content()
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .glassEffect(.regular, in: RoundedRectangle(cornerRadius: 22))
    }
}
