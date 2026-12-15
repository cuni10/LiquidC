import SwiftUI
import UIKit
import UniformTypeIdentifiers

@MainActor
private struct SmartMarkdownTextView: UIViewRepresentable {
    @Binding var text: String
    var onFocusChanged: (Bool) -> Void

    func makeCoordinator() -> Coordinator {
        Coordinator(self)
    }

    func makeUIView(context: Context) -> UITextView {
        let tv = UITextView()
        tv.delegate = context.coordinator
        tv.backgroundColor = .clear
        tv.font = UIFont.monospacedSystemFont(ofSize: 13.5, weight: .regular)
        tv.textColor = UIColor(Color.onSurface)
        tv.tintColor = UIColor(Color.neonLime)
        tv.isScrollEnabled = true
        tv.alwaysBounceVertical = true
        tv.keyboardAppearance = .dark
        tv.keyboardDismissMode = .interactive
        tv.autocapitalizationType = .sentences
        tv.autocorrectionType = .default
        tv.textContainerInset = UIEdgeInsets(top: 10, left: 8, bottom: 38, right: 8)
        tv.text = text
        return tv
    }

    func updateUIView(_ uiView: UITextView, context: Context) {
        context.coordinator.parent = self
        if uiView.text != text {
            let previousRange = uiView.selectedRange
            uiView.text = text
            let len = (uiView.text as NSString).length
            uiView.selectedRange = NSRange(location: min(previousRange.location, len), length: 0)
        }
    }

    @MainActor
    final class Coordinator: NSObject, UITextViewDelegate {
        var parent: SmartMarkdownTextView
        var hasFocusedOnce = false

        init(_ parent: SmartMarkdownTextView) {
            self.parent = parent
        }

        func textViewDidBeginEditing(_ textView: UITextView) {
            parent.onFocusChanged(true)
            if !hasFocusedOnce {
                hasFocusedOnce = true
                DispatchQueue.main.async {
                    let end = (textView.text as NSString).length
                    textView.selectedRange = NSRange(location: end, length: 0)
                    textView.scrollRangeToVisible(textView.selectedRange)
                }
            }
        }

        func textViewDidEndEditing(_ textView: UITextView) {
            parent.onFocusChanged(false)
        }

        func textViewDidChange(_ textView: UITextView) {
            parent.text = textView.text ?? ""
            textView.scrollRangeToVisible(textView.selectedRange)
        }

        func textViewDidChangeSelection(_ textView: UITextView) {
            if textView.isFirstResponder {
                textView.scrollRangeToVisible(textView.selectedRange)
            }
        }
    }
}

private enum ActivityEditorMode: String, CaseIterable, Sendable {
    case activity = "Actividad"
    case category = "Categoría"
}

/// Editor Liquid Glass para crear o modificar actividades y gestionar categorías por separado.
struct ActivityEditorSheet: View {
    @ObservedObject var store: FirestoreManager
    let existingActivity: ActivityItem?
    var preselectedCategoryId: String? = nil

    @Environment(\.dismiss) private var dismiss

    @State private var mode: ActivityEditorMode = .activity
    @State private var name: String = ""
    @State private var selectedCategoryId: String = ""
    @State private var newCategoryName: String = ""
    @State private var selectedCategoryIcon: String = "widget"
    @State private var categoryFeedback: String = ""
    @State private var categoryPendingArchive: CategoryItem? = nil

    @State private var markdownContent: String = ""
    @State private var isPreviewingMarkdown: Bool = false
    @State private var isMarkdownFocused: Bool = false
    @State private var attachments: [AttachmentItem] = []
    @State private var isShowingFileImporter = false
    @State private var uploadStatus: String = ""

    private var showModeSwitcher: Bool {
        existingActivity == nil && preselectedCategoryId == nil
    }

    private var canSaveActivity: Bool {
        !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !selectedCategoryId.isEmpty
    }

    private var navigationTitleText: String {
        if existingActivity != nil {
            return "Editar actividad"
        }
        return mode == .category ? "Categorías" : "Nueva actividad"
    }

    var body: some View {
        NavigationStack {
            ZStack {
                Color.liquidBlack.ignoresSafeArea()

                RadialGradient(
                    colors: [Color.neonLime.opacity(0.08), Color.liquidDeepSurface.opacity(0.55), Color.liquidBlack],
                    center: .topLeading,
                    startRadius: 12,
                    endRadius: 420
                )
                .ignoresSafeArea()

                ScrollViewReader { scrollProxy in
                    ScrollView(.vertical, showsIndicators: false) {
                        GlassEffectContainer(spacing: 14) {
                            VStack(spacing: 14) {
                                if showModeSwitcher {
                                    modeSwitcherBar
                                }

                                if mode == .activity {
                                    activityModeContent
                                } else {
                                    categoryModeContent
                                }
                            }
                            .padding(.horizontal, 16)
                            .padding(.vertical, 14)
                        }
                    }
                    .scrollDismissesKeyboard(.interactively)
                    .onChange(of: isMarkdownFocused) { _, focused in
                        if focused {
                            DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) {
                                withAnimation(.easeOut(duration: 0.25)) {
                                    scrollProxy.scrollTo("markdownEditorCard", anchor: .top)
                                }
                            }
                        }
                    }
                }
            }
            .navigationTitle(navigationTitleText)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItemGroup(placement: .keyboard) {
                    if mode == .activity && isMarkdownFocused && !isPreviewingMarkdown {
                        Button {
                            let normalized = MinimalMarkdownView.normalizeLineEndings(markdownContent)
                            let prefix = normalized.isEmpty || normalized.hasSuffix("\n") ? "" : "\n"
                            markdownContent = normalized + prefix + "- [ ] "
                        } label: {
                            Label("Checkbox", systemImage: "checklist")
                                .foregroundStyle(Color.neonLime)
                        }
                    }
                    Spacer()
                    Button("Listo") {
                        UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
                    }
                    .fontWeight(.semibold)
                    .foregroundStyle(Color.neonLime)
                }
                ToolbarItem(placement: .cancellationAction) {
                    Button(mode == .category ? "Cerrar" : "Cancelar") { dismiss() }
                        .foregroundStyle(Color.onSurfaceVariant)
                }
                ToolbarItem(placement: .confirmationAction) {
                    if mode == .activity {
                        Button("Guardar") {
                            let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
                            guard !trimmed.isEmpty, !selectedCategoryId.isEmpty else { return }
                            store.saveActivity(
                                existingId: existingActivity?.id,
                                name: trimmed,
                                categoryId: selectedCategoryId,
                                markdownContent: markdownContent,
                                attachments: attachments
                            )
                            dismiss()
                        }
                        .fontWeight(.bold)
                        .foregroundStyle(canSaveActivity ? Color.neonLime : Color.onSurfaceVariant.opacity(0.45))
                        .disabled(!canSaveActivity)
                    } else {
                        Button("Listo") { dismiss() }
                            .fontWeight(.semibold)
                            .foregroundStyle(Color.neonLime)
                    }
                }
            }
            .onAppear {
                if let existingActivity {
                    mode = .activity
                    name = existingActivity.name
                    selectedCategoryId = existingActivity.categoryId
                    markdownContent = existingActivity.markdownContent
                    attachments = existingActivity.attachments
                } else if let preselectedCategoryId {
                    mode = .activity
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
            .alert(
                "Archivar categoría",
                isPresented: Binding(
                    get: { categoryPendingArchive != nil },
                    set: { if !$0 { categoryPendingArchive = nil } }
                ),
                presenting: categoryPendingArchive
            ) { cat in
                Button("Archivar", role: .destructive) {
                    store.setCategoryArchived(cat.id, isArchived: true)
                    if selectedCategoryId == cat.id {
                        selectedCategoryId = store.activeCategories.first?.id ?? ""
                    }
                    categoryPendingArchive = nil
                }
                Button("Cancelar", role: .cancel) {
                    categoryPendingArchive = nil
                }
            } message: { cat in
                Text("Se ocultará \"\(cat.name)\" del panel y la barra. Tu historial de actividad se mantiene intacto.")
            }
        }
        .preferredColorScheme(.dark)
    }

    private var modeSwitcherBar: some View {
        HStack(spacing: 6) {
            modePillButton(for: .activity, icon: .addCircle)
            modePillButton(for: .category, icon: .widget)
        }
        .padding(4)
        .glassEffect(.regular.interactive(), in: .capsule)
    }

    private func modePillButton(for targetMode: ActivityEditorMode, icon: SolarIconKind) -> some View {
        let isActive = mode == targetMode
        return Button {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            withAnimation(.snappy(duration: 0.2)) {
                mode = targetMode
            }
        } label: {
            HStack(spacing: 7) {
                SolarIcon(
                    kind: icon,
                    size: 15,
                    color: isActive ? .liquidBlack : .onSurfaceVariant,
                    lineWidth: 1.9
                )
                Text(targetMode.rawValue)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(isActive ? Color.liquidBlack : Color.onSurfaceVariant)
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 9)
            .background(
                isActive ? Color.neonLime : Color.clear,
                in: Capsule()
            )
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private var activityModeContent: some View {
        editorCard(title: "ACTIVIDAD") {
            VStack(alignment: .leading, spacing: 12) {
                TextField("Nombre (ej. Salir a correr)", text: $name)
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(Color.onSurface)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 12)
                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(Color.white.opacity(0.09), lineWidth: 1)
                    )

                if store.activeCategories.isEmpty {
                    Button {
                        withAnimation(.snappy(duration: 0.2)) {
                            mode = .category
                        }
                    } label: {
                        HStack(spacing: 8) {
                            SolarIcon(kind: .addCircle, size: 16, color: .neonLime)
                            Text("Crear una categoría primero")
                                .font(.system(size: 13.5, weight: .semibold))
                                .foregroundStyle(Color.neonLime)
                        }
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 10)
                        .background(Color.neonLime.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
                    }
                    .buttonStyle(.plain)
                } else {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 8) {
                            ForEach(store.activeCategories) { cat in
                                let isSelected = selectedCategoryId == cat.id
                                Button {
                                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                    selectedCategoryId = cat.id
                                } label: {
                                    HStack(spacing: 7) {
                                        SolarIcon(
                                            kind: SolarIconKind.forCategory(cat),
                                            size: 14,
                                            color: isSelected ? .neonLime : .onSurfaceVariant,
                                            lineWidth: 1.8
                                        )
                                        Text(cat.name)
                                            .font(.system(size: 13, weight: isSelected ? .semibold : .medium))
                                            .foregroundStyle(isSelected ? Color.neonLime : Color.onSurface)
                                            .lineLimit(1)
                                    }
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 8)
                                    .background(
                                        isSelected ? Color.neonLime.opacity(0.16) : Color.white.opacity(0.05),
                                        in: Capsule()
                                    )
                                    .overlay(
                                        Capsule().strokeBorder(
                                            isSelected ? Color.neonLime.opacity(0.75) : Color.white.opacity(0.08),
                                            lineWidth: 1
                                        )
                                    )
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(.vertical, 2)
                    }
                }
            }
        }

        editorCard(title: "RUTINA O APUNTES (.MD)") {
            VStack(alignment: .leading, spacing: 10) {
                HStack(spacing: 8) {
                    Button {
                        isPreviewingMarkdown = false
                        let normalized = MinimalMarkdownView.normalizeLineEndings(markdownContent)
                        let prefix = normalized.isEmpty || normalized.hasSuffix("\n") ? "" : "\n"
                        markdownContent = normalized + prefix + "- [ ] "
                    } label: {
                        Label("Checkbox", systemImage: "checklist")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                            .padding(.horizontal, 11)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.06), in: Capsule())
                            .overlay(Capsule().strokeBorder(Color.white.opacity(0.09), lineWidth: 1))
                    }
                    .buttonStyle(.plain)

                    Spacer()

                    Button {
                        isPreviewingMarkdown.toggle()
                    } label: {
                        Text(isPreviewingMarkdown ? "Editar" : "Vista previa")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                            .padding(.horizontal, 11)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.06), in: Capsule())
                            .overlay(Capsule().strokeBorder(Color.white.opacity(0.09), lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                }

                if isPreviewingMarkdown {
                    MinimalMarkdownView(markdown: markdownContent) { lineIndex in
                        markdownContent = MinimalMarkdownView.toggleCheckbox(in: markdownContent, atLine: lineIndex)
                    }
                    .padding(12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(Color.white.opacity(0.07), lineWidth: 1)
                    )
                } else {
                    SmartMarkdownTextView(text: $markdownContent) { focused in
                        isMarkdownFocused = focused
                    }
                    .frame(height: 240)
                    .padding(6)
                    .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(
                                isMarkdownFocused ? Color.neonLime.opacity(0.55) : Color.white.opacity(0.08),
                                lineWidth: 1
                            )
                    )
                }
            }
        }
        .id("markdownEditorCard")

        editorCard(title: "ADJUNTOS") {
            VStack(alignment: .leading, spacing: 10) {
                Button {
                    isShowingFileImporter = true
                } label: {
                    HStack(spacing: 9) {
                        Image(systemName: "icloud.and.arrow.up")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                        Text("Subir archivo PDF o Imagen...")
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                        Spacer()
                    }
                    .padding(.horizontal, 13)
                    .padding(.vertical, 10)
                    .glassEffect(.regular.interactive(), in: RoundedRectangle(cornerRadius: 14))
                }
                .buttonStyle(.plain)

                if !uploadStatus.isEmpty {
                    Text(uploadStatus)
                        .font(.system(size: 11.5))
                        .foregroundStyle(Color.onSurfaceVariant)
                }

                ForEach(attachments) { item in
                    HStack(spacing: 10) {
                        Text(item.name)
                            .font(.system(size: 13, weight: .medium))
                            .foregroundStyle(Color.onSurface)
                            .lineLimit(1)
                        Spacer()
                        Text(item.type.uppercased())
                            .font(.system(size: 10.5, weight: .bold, design: .monospaced))
                            .foregroundStyle(Color.neonLime)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 3)
                            .background(Color.neonLime.opacity(0.14), in: Capsule())

                        Button {
                            attachments.removeAll { $0.id == item.id }
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 15))
                                .foregroundStyle(Color.onSurfaceVariant)
                        }
                        .buttonStyle(.plain)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 8)
                    .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 12))
                }
            }
        }

        if let existingActivity {
            Button(role: .destructive) {
                store.setActivityArchived(existingActivity.id, isArchived: true)
                dismiss()
            } label: {
                HStack(spacing: 8) {
                    Image(systemName: "archivebox")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundStyle(Color.red)
                    Text("Archivar Actividad")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(Color.red)
                }
                .frame(maxWidth: .infinity)
                .padding(.vertical, 12)
                .background(Color.red.opacity(0.12), in: RoundedRectangle(cornerRadius: 16))
                .overlay(
                    RoundedRectangle(cornerRadius: 16)
                        .strokeBorder(Color.red.opacity(0.28), lineWidth: 1)
                )
            }
            .buttonStyle(.plain)
        }
    }

    @ViewBuilder
    private var categoryModeContent: some View {
        let trimmedCat = newCategoryName.trimmingCharacters(in: .whitespacesAndNewlines)

        editorCard(title: "NUEVA CATEGORÍA") {
            VStack(alignment: .leading, spacing: 14) {
                TextField("Nombre de la categoría...", text: $newCategoryName)
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(Color.onSurface)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 12)
                    .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(Color.white.opacity(0.09), lineWidth: 1)
                    )

                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 6), spacing: 10) {
                    ForEach(SolarIconKind.selectableCategoryIcons) { option in
                        let isChosen = selectedCategoryIcon == option.key
                        Button {
                            UIImpactFeedbackGenerator(style: .light).impactOccurred()
                            selectedCategoryIcon = option.key
                        } label: {
                            SolarIcon(
                                kind: option.kind,
                                size: 18,
                                color: isChosen ? .liquidBlack : .onSurfaceVariant,
                                lineWidth: 1.8
                            )
                            .frame(width: 40, height: 40)
                            .background(
                                isChosen ? Color.neonLime : Color.white.opacity(0.06),
                                in: Circle()
                            )
                            .overlay(
                                Circle().strokeBorder(
                                    isChosen ? Color.neonLime : Color.white.opacity(0.09),
                                    lineWidth: 1
                                )
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }

                Button {
                    guard !trimmedCat.isEmpty else { return }
                    UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                    store.createCategory(name: trimmedCat, icon: selectedCategoryIcon)
                    if let created = store.activeCategories.last {
                        selectedCategoryId = created.id
                    }
                    newCategoryName = ""
                    categoryFeedback = "Categoría creada ✓"
                } label: {
                    Text("Crear categoría")
                        .font(.system(size: 14, weight: .bold))
                        .foregroundStyle(trimmedCat.isEmpty ? Color.onSurfaceVariant : Color.liquidBlack)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 11)
                        .background(
                            trimmedCat.isEmpty ? Color.white.opacity(0.08) : Color.neonLime,
                            in: Capsule()
                        )
                }
                .buttonStyle(.plain)
                .disabled(trimmedCat.isEmpty)

                if !categoryFeedback.isEmpty {
                    Text(categoryFeedback)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(Color.neonLime)
                }
            }
        }

        editorCard(title: "TUS CATEGORÍAS") {
            VStack(spacing: 10) {
                if store.activeCategories.isEmpty {
                    Text("No hay categorías activas.")
                        .font(.system(size: 13))
                        .foregroundStyle(Color.onSurfaceVariant)
                        .padding(.vertical, 6)
                } else {
                    ForEach(store.activeCategories) { cat in
                        let actCount = store.activeActivities(for: cat.id).count
                        HStack(spacing: 12) {
                            Button {
                                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                let currentKey = SolarIconKind.forCategory(cat).rawValue
                                let opts = SolarIconKind.selectableCategoryIcons
                                let idx = opts.firstIndex(where: { $0.key == currentKey }) ?? 0
                                let next = opts[(idx + 1) % opts.count]
                                store.updateCategoryIcon(categoryId: cat.id, icon: next.key)
                            } label: {
                                SolarIcon(kind: SolarIconKind.forCategory(cat), size: 17, color: .neonLime)
                                    .frame(width: 36, height: 36)
                                    .glassEffect(.regular.interactive(), in: .circle)
                            }
                            .buttonStyle(.plain)

                            VStack(alignment: .leading, spacing: 2) {
                                Text(cat.name)
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundStyle(Color.onSurface)
                                    .lineLimit(1)
                                Text("\(actCount) \(actCount == 1 ? "actividad" : "actividades")")
                                    .font(.system(size: 11.5))
                                    .foregroundStyle(Color.onSurfaceVariant)
                            }

                            Spacer()

                            Button {
                                UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                                categoryPendingArchive = cat
                            } label: {
                                Image(systemName: "trash")
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundStyle(Color.red)
                                    .frame(width: 32, height: 32)
                                    .background(Color.red.opacity(0.14), in: Circle())
                                    .overlay(Circle().strokeBorder(Color.red.opacity(0.28), lineWidth: 1))
                            }
                            .buttonStyle(.plain)
                            .accessibilityLabel("Archivar \(cat.name)")
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 9)
                        .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14)
                                .strokeBorder(Color.white.opacity(0.07), lineWidth: 1)
                        )
                    }
                }
            }
        }
    }

    @ViewBuilder
    private func editorCard<Content: View>(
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
