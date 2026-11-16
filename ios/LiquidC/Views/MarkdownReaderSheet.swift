import SwiftUI

/// Vista de SOLO LECTURA para visualizar rutinas en Markdown y abrir adjuntos en Firebase Storage,
/// evitando ediciones o borrados accidentales durante el uso diario.
struct MarkdownReaderSheet: View {
    let activity: ActivityItem
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ZStack {
                Color.liquidDeepSurface.ignoresSafeArea()

                ScrollView {
                    VStack(alignment: .leading, spacing: 18) {
                        if !activity.markdownContent.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            Text(parsedMarkdown)
                                .font(.system(size: 15))
                                .foregroundStyle(.white.opacity(0.92))
                                .lineSpacing(5)
                                .textSelection(.enabled)
                        } else {
                            Text("Sin notas en Markdown para esta actividad.")
                                .font(.system(size: 14))
                                .foregroundStyle(.white.opacity(0.5))
                        }

                        if !activity.attachments.isEmpty {
                            Divider().overlay(Color.white.opacity(0.12))

                            Text("ARCHIVOS ADJUNTOS (FIREBASE STORAGE)")
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundStyle(Color.neonLime)

                            ForEach(activity.attachments) { item in
                                if let url = URL(string: item.url) {
                                    Link(destination: url) {
                                        HStack {
                                            Image(systemName: item.type == "pdf" ? "doc.richtext.fill" : "photo.fill")
                                                .foregroundStyle(Color.neonLime)
                                            Text(item.name)
                                                .font(.system(size: 14, weight: .medium))
                                                .foregroundStyle(.white)
                                            Spacer()
                                            Image(systemName: "arrow.up.right.square")
                                                .foregroundStyle(.white.opacity(0.55))
                                        }
                                        .padding(12)
                                        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))
                                    }
                                }
                            }
                        }
                    }
                    .padding(20)
                }
            }
            .navigationTitle(activity.name)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Cerrar") { dismiss() }
                        .foregroundStyle(Color.neonLime)
                }
            }
        }
        .preferredColorScheme(.dark)
    }

    private var parsedMarkdown: AttributedString {
        if let attr = try? AttributedString(
            markdown: activity.markdownContent,
            options: AttributedString.MarkdownParsingOptions(interpretedSyntax: .inlineOnlyPreservingWhitespace)
        ) {
            return attr
        }
        return AttributedString(activity.markdownContent)
    }
}
