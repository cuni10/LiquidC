import SwiftUI
import UniformTypeIdentifiers

/// Editor dedicado (separado de la vista de lectura) para crear o modificar actividades,
/// crear categorías con selector de íconos Solar, redactar Markdown, subir PDFs/imágenes y Archivar.
struct ActivityEditorSheet: View {
    @ObservedObject var store: FirestoreManager
    let existingActivity: ActivityItem?
    var preselectedCategoryId: String? = nil

    @Environment(\.dismiss) private var dismiss

    @State private var name: String = ""
    @State private var selectedCategoryId: String = "cat_fisica"
    @State private var newCategoryName: String = ""
    @State private var newCategoryIcon: String = "widget"
    @State private var markdownContent: String = ""
    @State private var attachments: [AttachmentItem] = []
    @State private var isShowingFileImporter = false
    @State private var uploadStatus: String = ""

    var body: some View {
        NavigationStack {
            Form {
                Section("Actividad") {
                    TextField("Nombre (ej. Salir a correr)", text: $name)

                    Picker("Categoría", selection: $selectedCategoryId) {
                        ForEach(store.activeCategories) { cat in
                            HStack(spacing: 8) {
                                SolarIcon(kind: SolarIconKind.forCategory(cat), size: 15, color: .neonLime)
                                Text(cat.name)
                            }
                            .tag(cat.id)
                        }
                    }
                }

                Section("Crear Nueva Categoría") {
                    TextField("Nombre de categoría...", text: $newCategoryName)

                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 10) {
                            ForEach(SolarIconKind.selectableCategoryIcons) { option in
                                let isChosen = newCategoryIcon == option.key
                                Button {
                                    newCategoryIcon = option.key
                                } label: {
                                    SolarIcon(
                                        kind: option.kind,
                                        size: 18,
                                        color: isChosen ? .liquidBlack : .onSurfaceVariant,
                                        lineWidth: 1.8
                                    )
                                    .frame(width: 38, height: 38)
                                    .background(
                                        isChosen ? Color.neonLime : Color.surfaceContainerHigh,
                                        in: Circle()
                                    )
                                    .overlay(
                                        Circle().stroke(
                                            isChosen ? Color.neonLime : Color.outlineVariantStroke,
                                            lineWidth: 1
                                        )
                                    )
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(.vertical, 4)
                    }

                    Button("Crear categoría") {
                        store.createCategory(name: newCategoryName, icon: newCategoryIcon)
                        if let last = store.activeCategories.last {
                            selectedCategoryId = last.id
                        }
                        newCategoryName = ""
                    }
                    .disabled(newCategoryName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    .foregroundStyle(Color.neonLime)
                }

                Section("Rutina o Apuntes en Markdown") {
                    TextEditor(text: $markdownContent)
                        .frame(minHeight: 160)
                        .font(.system(size: 14, design: .monospaced))
                }

                Section("Adjuntos en Firebase Storage (PDF / Imágenes)") {
                    Button {
                        isShowingFileImporter = true
                    } label: {
                        Label("Subir archivo PDF o Imagen...", systemImage: "icloud.and.arrow.up")
                            .foregroundStyle(Color.neonLime)
                    }

                    if !uploadStatus.isEmpty {
                        Text(uploadStatus)
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }

                    ForEach(attachments) { item in
                        HStack {
                            Text(item.name)
                                .font(.subheadline)
                            Spacer()
                            Text(item.type.uppercased())
                                .font(.caption2)
                                .foregroundStyle(Color.neonLime)
                        }
                    }
                }

                if let existingActivity {
                    Section {
                        Button(role: .destructive) {
                            store.setActivityArchived(existingActivity.id, isArchived: true)
                            dismiss()
                        } label: {
                            Label("Archivar Actividad (Soft Delete)", systemImage: "archivebox")
                        }
                    }
                }
            }
            .navigationTitle(existingActivity == nil ? "Nueva Actividad" : "Editar Actividad")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancelar") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Guardar") {
                        store.saveActivity(
                            existingId: existingActivity?.id,
                            name: name,
                            categoryId: selectedCategoryId,
                            markdownContent: markdownContent,
                            attachments: attachments
                        )
                        dismiss()
                    }
                    .fontWeight(.bold)
                    .foregroundStyle(Color.neonLime)
                }
            }
            .onAppear {
                if let existingActivity {
                    name = existingActivity.name
                    selectedCategoryId = existingActivity.categoryId
                    markdownContent = existingActivity.markdownContent
                    attachments = existingActivity.attachments
                } else if let preselectedCategoryId {
                    selectedCategoryId = preselectedCategoryId
                } else if let firstCat = store.activeCategories.first {
                    selectedCategoryId = firstCat.id
                }
            }
            .fileImporter(
                isPresented: $isShowingFileImporter,
                allowedContentTypes: [.pdf, .png, .jpeg, .image]
            ) { result in
                guard case .success(let fileURL) = result else { return }
                Task {
                    let accessed = fileURL.startAccessingSecurityScopedResource()
                    defer { if accessed { fileURL.stopAccessingSecurityScopedResource() } }
                    guard let data = try? Data(contentsOf: fileURL) else { return }
                    let fileName = fileURL.lastPathComponent
                    let contentType = fileName.lowercased().hasSuffix(".pdf") ? "application/pdf" : "image/jpeg"
                    uploadStatus = "Subiendo \(fileName)..."
                    do {
                        let uploaded = try await store.uploadAttachment(
                            activityId: existingActivity?.id ?? "draft",
                            fileName: fileName,
                            data: data,
                            contentType: contentType
                        )
                        attachments.append(uploaded)
                        uploadStatus = "Subido: \(uploaded.name)"
                    } catch {
                        uploadStatus = error.localizedDescription
                    }
                }
            }
        }
        .preferredColorScheme(.dark)
    }
}
