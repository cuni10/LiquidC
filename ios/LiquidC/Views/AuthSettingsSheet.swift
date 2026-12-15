import PhotosUI
import SwiftUI

struct AuthSettingsSheet: View {
    @ObservedObject var store: FirestoreManager
    @ObservedObject var wallpaperStore: LocalWallpaperStore

    @Environment(\.dismiss) private var dismiss
    @State private var selectedPhotoItem: PhotosPickerItem?
    @State private var categoryPendingArchive: CategoryItem? = nil
    @State private var isShowingArchivedSheet = false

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
                        VStack(spacing: 16) {
                            // SECCIÓN 1: FONDO Y AMBIENTE
                            settingsCard(title: "FONDO Y AMBIENTE") {
                                VStack(alignment: .leading, spacing: 14) {
                                    PhotosPicker(selection: $selectedPhotoItem, matching: .images) {
                                        HStack(spacing: 10) {
                                            SolarIcon(kind: .gallery, size: 17, color: .neonLime)
                                            Text("Seleccionar imagen de fondo...")
                                                .font(.system(size: 14, weight: .semibold))
                                                .foregroundStyle(Color.neonLime)
                                            Spacer()
                                            Image(systemName: "chevron.right")
                                                .font(.system(size: 12, weight: .semibold))
                                                .foregroundStyle(Color.onSurfaceVariant)
                                        }
                                        .padding(.horizontal, 14)
                                        .padding(.vertical, 11)
                                        .glassEffect(.regular.interactive(), in: RoundedRectangle(cornerRadius: 14))
                                    }

                                    VStack(alignment: .leading, spacing: 8) {
                                        HStack {
                                            Text("Oscurecimiento")
                                                .font(.system(size: 13, weight: .medium))
                                                .foregroundStyle(Color.onSurface)
                                            Spacer()
                                            Text("\(Int((wallpaperStore.dimmingOpacity * 100).rounded()))%")
                                                .font(.system(size: 12, weight: .semibold, design: .monospaced))
                                                .foregroundStyle(Color.neonLime)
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
                                    .padding(.horizontal, 4)
                                }
                            }

                            // SECCIÓN 2: MENÚ INFERIOR E ÍCONOS (máx. 3 categorías + Todas + Estadísticas = 5)
                            settingsCard(title: "MENÚ INFERIOR (MÁX. 5 ÍCONOS · \(store.bottomBarEnabledCount)/3 CAT.)") {
                                VStack(spacing: 10) {
                                    ForEach(store.activeCategories) { cat in
                                        let isEnabled = store.isCategoryInBottomBar(cat.id)
                                        let limitReached = !isEnabled && store.bottomBarEnabledCount >= FirestoreManager.maxBottomBarCategories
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

                                            Text(cat.name)
                                                .font(.system(size: 14, weight: .medium))
                                                .foregroundStyle(Color.onSurface)
                                                .lineLimit(1)

                                            Spacer(minLength: 8)

                                            Toggle(
                                                "",
                                                isOn: Binding(
                                                    get: { isEnabled },
                                                    set: { _ in store.toggleBottomBarCategory(cat.id) }
                                                )
                                            )
                                            .labelsHidden()
                                            .tint(Color.neonLime)
                                            .disabled(limitReached)

                                            Button {
                                                UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                                                categoryPendingArchive = cat
                                            } label: {
                                                Image(systemName: "trash")
                                                    .font(.system(size: 12.5, weight: .semibold))
                                                    .foregroundStyle(Color.red)
                                                    .frame(width: 30, height: 30)
                                                    .background(Color.red.opacity(0.14), in: Circle())
                                                    .overlay(Circle().strokeBorder(Color.red.opacity(0.28), lineWidth: 1))
                                            }
                                            .buttonStyle(.plain)
                                            .accessibilityLabel("Archivar \(cat.name)")
                                        }
                                        .padding(.horizontal, 12)
                                        .padding(.vertical, 8)
                                        .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14))
                                        .overlay(
                                            RoundedRectangle(cornerRadius: 14)
                                                .strokeBorder(Color.white.opacity(0.07), lineWidth: 1)
                                        )
                                    }
                                }
                            }

                            // SECCIÓN 3: ELEMENTOS ARCHIVADOS
                            let archivedTotal = store.archivedCategories.count + store.archivedActivities.count
                            settingsCard(title: "ELEMENTOS ARCHIVADOS") {
                                Button {
                                    isShowingArchivedSheet = true
                                } label: {
                                    HStack(spacing: 10) {
                                        Image(systemName: "archivebox")
                                            .font(.system(size: 16, weight: .semibold))
                                            .foregroundStyle(Color.neonLime)
                                        Text(archivedTotal > 0 ? "Ver archivados (\(archivedTotal))" : "Ver elementos archivados")
                                            .font(.system(size: 14, weight: .semibold))
                                            .foregroundStyle(Color.neonLime)
                                        Spacer()
                                        Image(systemName: "chevron.right")
                                            .font(.system(size: 12, weight: .semibold))
                                            .foregroundStyle(Color.onSurfaceVariant)
                                    }
                                    .padding(.horizontal, 14)
                                    .padding(.vertical, 11)
                                    .glassEffect(.regular.interactive(), in: RoundedRectangle(cornerRadius: 14))
                                }
                                .buttonStyle(.plain)
                            }

                            // SECCIÓN 4: CUENTA Y SINCRONIZACIÓN
                            settingsCard(title: "CUENTA Y SINCRONIZACIÓN") {
                                VStack(spacing: 12) {
                                    HStack(spacing: 10) {
                                        VStack(alignment: .leading, spacing: 3) {
                                            Text(store.currentUserEmail)
                                                .font(.system(size: 14, weight: .semibold))
                                                .foregroundStyle(Color.onSurface)
                                                .lineLimit(1)
                                            Text(store.isOnline ? "Conectado a la nube" : "Modo sin conexión")
                                                .font(.system(size: 11.5))
                                                .foregroundStyle(Color.onSurfaceVariant)
                                        }

                                        Spacer()

                                        HStack(spacing: 6) {
                                            Circle()
                                                .fill(store.isOnline ? Color.neonLime : Color.red)
                                                .frame(width: 7, height: 7)
                                            Text(store.syncStatusText)
                                                .font(.system(size: 11.5, weight: .semibold, design: .monospaced))
                                                .foregroundStyle(store.isOnline ? Color.neonLime : Color.onSurfaceVariant)
                                        }
                                        .padding(.horizontal, 10)
                                        .padding(.vertical, 6)
                                        .background(Color.white.opacity(0.06), in: Capsule())
                                    }
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 10)
                                    .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 14))

                                    Button(role: .destructive) {
                                        store.logoutAndReset()
                                        dismiss()
                                    } label: {
                                        HStack(spacing: 8) {
                                            SolarIcon(kind: .logout, size: 16, color: .red)
                                            Text("Cerrar sesión")
                                                .font(.system(size: 14, weight: .semibold))
                                                .foregroundStyle(Color.red)
                                        }
                                        .frame(maxWidth: .infinity)
                                        .padding(.vertical, 11)
                                        .background(Color.red.opacity(0.12), in: RoundedRectangle(cornerRadius: 14))
                                        .overlay(
                                            RoundedRectangle(cornerRadius: 14)
                                                .strokeBorder(Color.red.opacity(0.28), lineWidth: 1)
                                        )
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                        }
                        .padding(.horizontal, 16)
                        .padding(.vertical, 14)
                    }
                }
            }
            .navigationTitle("Ajustes")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Listo") { dismiss() }
                        .fontWeight(.semibold)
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
            .sheet(isPresented: $isShowingArchivedSheet) {
                ArchivedItemsSheet(store: store)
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

    @ViewBuilder
    private func settingsCard<Content: View>(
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
