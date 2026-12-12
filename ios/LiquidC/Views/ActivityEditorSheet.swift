import SwiftUI
import UniformTypeIdentifiers

/// Editor dedicado (separado de la vista de lectura) para crear o modificar actividades,
/// asignar o cambiar el ícono Solar de la categoría, crear categorías, redactar Markdown y subir adjuntos.
struct ActivityEditorSheet: View {
    @ObservedObject var store: FirestoreManager
    let existingActivity: ActivityItem?
    var preselectedCategoryId: String? = nil

    @Environment(\.dismiss) private var dismiss

    @State private var name: String = ""
    @State private var selectedCategoryId: String = "cat_fisica"
    @State private var newCategoryName: String = ""
    @State private var selectedCategoryIcon: String = "widget"
    @State private var markdownContent: String = ""
    @State private var isPreviewingMarkdown: Bool = false
    @State private var attachments: [AttachmentItem] = []
    @State private var isShowingFileImporter = false
    @State private var uploadStatus: String = ""

    private var selectedCategory: CategoryItem? {
        store.activeCategories.first(where: { $0.id == selectedCategoryId })
    }

    private var selectedCategoryIconChanged: Bool {
        guard let cat = selectedCategory else { return false }
        return SolarIconKind.forCategory(cat).rawValue != selectedCategoryIcon
    }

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

                    iconPickerCarousel

                    if selectedCategoryIconChanged {
                        Button {
                            store.updateCategoryIcon(categoryId: selectedCategoryId, icon: selectedCategoryIcon)
                        } label: {
                            Label("Aplicar ícono a categoría", systemImage: "checkmark.circle.fill")
                                .foregroundStyle(Color.neonLime)
                        }
                    }
                }

                Section("Crear Nueva Categoría") {
                    HStack {
                        TextField("Nombre de categoría...", text: $newCategoryName)
                        Button("Crear") {
                            store.createCategory(name: newCategoryName, icon: selectedCategoryIcon)
                            if let last = store.activeCategories.last {
                                selectedCategoryId = last.id
                            }
                            newCategoryName = ""
                        }
                        .disabled(newCategoryName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                        .foregroundStyle(Color.neonLime)
                    }
                }

                Section("Rutina o Apuntes en Markdown") {
                    HStack(spacing: 10) {
                        Button {
                            isPreviewingMarkdown = false
                            let normalized = MinimalMarkdownView.normalizeLineEndings(markdownContent)
                            let prefix = normalized.isEmpty || normalized.hasSuffix("\n") ? "" : "\n"
                            markdownContent = normalized + prefix + "- [ ] "
                        } label: {
                            Label("Checkbox", systemImage: "checklist")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundStyle(Color.neonLime)
                        }
                        .buttonStyle(.borderless)

                        Spacer()

                        Button(isPreviewingMarkdown ? "Editar" : "Vista previa") {
                            isPreviewingMarkdown.toggle()
                        }
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundStyle(Color.neonLime)
                        .buttonStyle(.borderless)
                    }

                    if isPreviewingMarkdown {
                        MinimalMarkdownView(markdown: markdownContent) { lineIndex in
                            markdownContent = MinimalMarkdownView.toggleCheckbox(in: markdownContent, atLine: lineIndex)
                        }
                        .padding(.vertical, 6)
                    } else {
                        TextEditor(text: $markdownContent)
                            .frame(minHeight: 160)
                            .font(.system(size: 14, design: .monospaced))
                    }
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
                        if selectedCategoryIconChanged {
                            store.updateCategoryIcon(categoryId: selectedCategoryId, icon: selectedCategoryIcon)
                        }
                        if !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            store.saveActivity(
                                existingId: existingActivity?.id,
                                name: name,
                                categoryId: selectedCategoryId,
                                markdownContent: markdownContent,
                                attachments: attachments
                            )
                        }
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
                syncIconSelectionToCategory()
            }
            .onChange(of: selectedCategoryId) { _, _ in
                syncIconSelectionToCategory()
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

    private var iconPickerCarousel: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 10) {
                ForEach(SolarIconKind.selectableCategoryIcons) { option in
                    let isChosen = selectedCategoryIcon == option.key
                    Button {
                        selectedCategoryIcon = option.key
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
    }

    private func syncIconSelectionToCategory() {
        if let cat = store.activeCategories.first(where: { $0.id == selectedCategoryId }) {
            selectedCategoryIcon = SolarIconKind.forCategory(cat).rawValue
        }
    }
}
