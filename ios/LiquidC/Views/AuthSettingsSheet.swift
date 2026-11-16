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

                Section("Menú inferior") {
                    ForEach(store.activeCategories) { cat in
                        Toggle(
                            isOn: Binding(
                                get: { store.isCategoryInBottomBar(cat.id) },
                                set: { _ in store.toggleBottomBarCategory(cat.id) }
                            )
                        ) {
                            HStack(spacing: 10) {
                                SolarIcon(kind: SolarIconKind.forCategory(cat), size: 16, color: .onSurfaceVariant)
                                Text(cat.name)
                            }
                        }
                        .tint(Color.neonLime)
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
