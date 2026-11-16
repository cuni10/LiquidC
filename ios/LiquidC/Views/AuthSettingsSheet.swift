import PhotosUI
import SwiftUI

struct AuthSettingsSheet: View {
    @ObservedObject var store: FirestoreManager
    @ObservedObject var wallpaperStore: LocalWallpaperStore

    @Environment(\.dismiss) private var dismiss
    @State private var selectedPhotoItem: PhotosPickerItem?

    var body: some View {
        NavigationStack {
            Form {
                Section("Wallpaper") {
                    PhotosPicker(selection: $selectedPhotoItem, matching: .images) {
                        HStack(spacing: 10) {
                            SolarIcon(kind: .gallery, size: 16, color: .neonLime)
                            Text("Seleccionar imagen...")
                                .foregroundStyle(Color.neonLime)
                        }
                    }

                    Slider(
                        value: Binding(
                            get: { wallpaperStore.dimmingOpacity },
                            set: { wallpaperStore.updateDimming($0) }
                        ),
                        in: 0.45...0.95
                    )
                    .tint(Color.neonLime)
                }

                Section("Menú inferior e Íconos") {
                    ForEach(store.activeCategories) { cat in
                        HStack(spacing: 10) {
                            Button {
                                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                let currentKey = SolarIconKind.forCategory(cat).rawValue
                                let opts = SolarIconKind.selectableCategoryIcons
                                let idx = opts.firstIndex(where: { $0.key == currentKey }) ?? 0
                                let next = opts[(idx + 1) % opts.count]
                                store.updateCategoryIcon(categoryId: cat.id, icon: next.key)
                            } label: {
                                SolarIcon(kind: SolarIconKind.forCategory(cat), size: 16, color: .neonLime)
                                    .frame(width: 30, height: 30)
                                    .background(Color.surfaceContainerHigh, in: Circle())
                            }
                            .buttonStyle(.borderless)

                            Toggle(
                                cat.name,
                                isOn: Binding(
                                    get: { store.isCategoryInBottomBar(cat.id) },
                                    set: { _ in store.toggleBottomBarCategory(cat.id) }
                                )
                            )
                            .tint(Color.neonLime)
                        }
                    }
                }

                Section("Sesión") {
                    HStack {
                        Text(store.currentUserEmail)
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                        Spacer()
                        Text(store.syncStatusText)
                            .font(.caption)
                            .foregroundStyle(Color.neonLime)
                    }

                    Button(role: .destructive) {
                        store.logoutAndReset()
                        dismiss()
                    } label: {
                        HStack(spacing: 10) {
                            SolarIcon(kind: .logout, size: 16, color: .red)
                            Text("Cerrar sesión")
                        }
                    }
                }
            }
            .navigationTitle("Ajustes")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("OK") { dismiss() }
                        .foregroundStyle(Color.neonLime)
                }
            }
            .onChange(of: selectedPhotoItem) { _, newValue in
                guard let newValue else { return }
                Task {
                    if let data = try? await newValue.loadTransferable(type: Data.self) {
                        wallpaperStore.saveWallpaperData(data)
                    }
                }
            }
        }
        .preferredColorScheme(.dark)
    }
}
