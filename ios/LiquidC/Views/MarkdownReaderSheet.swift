import SwiftUI

/// Vista de lectura Markdown (con checkboxes interactivos) y acceso a adjuntos en Firebase Storage.
struct MarkdownReaderSheet: View {
    @ObservedObject var store: FirestoreManager
    let activity: ActivityItem
    @Environment(\.dismiss) private var dismiss

    private var currentActivity: ActivityItem {
        store.activities.first(where: { $0.id == activity.id }) ?? activity
    }

    var body: some View {
        NavigationStack {
            ZStack {
                Color.liquidBlack.ignoresSafeArea()

                RadialGradient(
                    colors: [Color.neonLime.opacity(0.08), Color.liquidDeepSurface.opacity(0.55), Color.liquidBlack],
                    center: .topTrailing,
                    startRadius: 20,
                    endRadius: 460
                )
                .ignoresSafeArea()

                ScrollView(.vertical, showsIndicators: false) {
                    GlassEffectContainer(spacing: 16) {
                        VStack(alignment: .leading, spacing: 16) {
                            MinimalMarkdownView(markdown: currentActivity.markdownContent) { lineIndex in
                                let updated = MinimalMarkdownView.toggleCheckbox(
                                    in: currentActivity.markdownContent,
                                    atLine: lineIndex
                                )
                                store.saveActivity(
                                    existingId: currentActivity.id,
                                    name: currentActivity.name,
                                    categoryId: currentActivity.categoryId,
                                    markdownContent: updated,
                                    attachments: currentActivity.attachments
                                )
                            }
                            .padding(18)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .glassEffect(.regular, in: RoundedRectangle(cornerRadius: 22))

                            if !currentActivity.attachments.isEmpty {
                                VStack(alignment: .leading, spacing: 10) {
                                    Text("ARCHIVOS ADJUNTOS")
                                        .font(.system(size: 11, weight: .bold))
                                        .tracking(1.1)
                                        .foregroundStyle(Color.onSurfaceVariant)
                                        .padding(.horizontal, 4)

                                    ForEach(currentActivity.attachments) { item in
                                        if let url = URL(string: item.url) {
                                            Link(destination: url) {
                                                HStack(spacing: 10) {
                                                    Image(systemName: item.type == "pdf" ? "doc.richtext.fill" : "photo.fill")
                                                        .foregroundStyle(Color.neonLime)
                                                    Text(item.name)
                                                        .font(.system(size: 14, weight: .medium))
                                                        .foregroundStyle(Color.onSurface)
                                                    Spacer()
                                                    Image(systemName: "arrow.up.right.square")
                                                        .foregroundStyle(Color.onSurfaceVariant)
                                                }
                                                .padding(12)
                                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
                                            }
                                        }
                                    }
                                }
                                .padding(16)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .glassEffect(.regular, in: RoundedRectangle(cornerRadius: 22))
                            }
                        }
                        .padding(16)
                    }
                }
            }
            .navigationTitle(currentActivity.name)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Cerrar") { dismiss() }
                        .fontWeight(.semibold)
                        .foregroundStyle(Color.neonLime)
                }
            }
        }
        .preferredColorScheme(.dark)
    }
}
