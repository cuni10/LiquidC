import SwiftUI

/// Pantalla Principal de Uso Diario en iOS 26:
/// - Capa 0: Fondo negro (#000000/#08080A) + Wallpaper vertical local fuertemente desenfocado y oscurecido.
/// - Capa 1: ScrollView con la Grilla Progresiva #ccff11, Categorías filtrables, Actividades (Optimistic UI 0 ms) y Archivados.
/// - Capa 2 (safeAreaInset superior): Barra Superior Fija en Liquid Glass que refracta el contenido en movimiento a 120 Hz.
struct DashboardView: View {
    @StateObject private var store = FirestoreManager()
    @StateObject private var wallpaperStore = LocalWallpaperStore()

    @State private var readingActivity: ActivityItem?
    @State private var editingActivity: ActivityItem?
    @State private var isCreatingNewActivity = false
    @State private var isShowingSettings = false
    @State private var inspectedHistoryDate: Date?
    @State private var isShowingHistoryAlert = false
    @State private var showArchivedSection = false

    var body: some View {
        ZStack {
            // CAPA 0: Base Oscura + Wallpaper Local con Blur Real y Dimming
            Color.liquidBlack.ignoresSafeArea()

            if let uiImage = wallpaperStore.customImage {
                GeometryReader { geo in
                    Image(uiImage: uiImage)
                        .resizable()
                        .scaledToFill()
                        .frame(width: geo.size.width, height: geo.size.height)
                        .blur(radius: 38)
                        .clipped()
                }
                .ignoresSafeArea()
            } else {
                // Textura ambiental sutil predeterminada si aún no se eligió foto
                RadialGradient(
                    colors: [Color.neonLime.opacity(0.11), Color.liquidDeepSurface, Color.liquidBlack],
                    center: .topLeading,
                    startRadius: 20,
                    endRadius: 520
                )
                .ignoresSafeArea()
            }

            Color.liquidBlack
                .opacity(wallpaperStore.dimmingOpacity)
                .ignoresSafeArea()

            // CAPA 1: Contenido Scrolleable que pasa por debajo de la Barra Superior Liquid Glass
            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 18) {
                    ProgressiveGitHubGridView(store: store) { pastDate in
                        inspectedHistoryDate = pastDate
                        isShowingHistoryAlert = true
                    }

                    ForEach(store.activeCategories) { category in
                        categorySection(for: category)
                    }

                    archivedSection
                }
                .padding(.horizontal, 16)
                .padding(.top, 8)
                .padding(.bottom, 40)
            }
            // CAPA 2: Barra Superior Fija Protagonista en Liquid Glass
            .safeAreaInset(edge: .top, spacing: 0) {
                LiquidGlassTopBar(
                    store: store,
                    onOpenNewActivity: { isCreatingNewActivity = true },
                    onOpenSettings: { isShowingSettings = true }
                )
            }
        }
        .preferredColorScheme(.dark)
        .sheet(item: $readingActivity) { act in
            MarkdownReaderSheet(activity: act)
        }
        .sheet(item: $editingActivity) { act in
            ActivityEditorSheet(store: store, existingActivity: act)
        }
        .sheet(isPresented: $isCreatingNewActivity) {
            ActivityEditorSheet(store: store, existingActivity: nil)
        }
        .sheet(isPresented: $isShowingSettings) {
            AuthSettingsSheet(store: store, wallpaperStore: wallpaperStore)
        }
        .alert("Historial (Solo Lectura)", isPresented: $isShowingHistoryAlert) {
            Button("Volver a Hoy") {
                store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
            }
            Button("Cerrar", role: .cancel) {}
        } message: {
            if let date = inspectedHistoryDate {
                let names = store.completedActivityNames(on: date)
                let iso = LogicalDateService.isoDateString(from: date)
                if names.isEmpty {
                    Text("\(iso): Sin actividades registradas.")
                } else {
                    Text("\(iso):\n• " + names.joined(separator: "\n• "))
                }
            }
        }
    }

    @ViewBuilder
    private func categorySection(for category: CategoryItem) -> some View {
        let isFiltered = store.activeCategoryFilterId == category.id
        let items = store.activeActivities(for: category.id)

        VStack(alignment: .leading, spacing: 10) {
            Button {
                UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                withAnimation(.snappy(duration: 0.22)) {
                    store.toggleCategoryFilter(category.id)
                }
            } label: {
                HStack(spacing: 6) {
                    Text(category.name.uppercased())
                        .font(.system(size: 12, weight: .bold))
                        .tracking(0.8)
                        .foregroundStyle(isFiltered ? Color.neonLime : Color.white.opacity(0.68))

                    Text("• Filtrar grilla")
                        .font(.system(size: 10, weight: .medium))
                        .foregroundStyle(isFiltered ? Color.neonLime : Color.white.opacity(0.35))

                    Spacer()
                }
            }
            .buttonStyle(.plain)

            VStack(spacing: 8) {
                ForEach(items) { activity in
                    activityRow(for: activity)
                }
            }
        }
        .padding(16)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 20, style: .continuous)
                .stroke(isFiltered ? Color.neonLime.opacity(0.45) : Color.white.opacity(0.08), lineWidth: 1)
        )
    }

    @ViewBuilder
    private func activityRow(for activity: ActivityItem) -> some View {
        let isDone = store.isCompleted(activity.id, on: store.selectedDate)

        HStack(spacing: 10) {
            // Toque principal: Marca o desmarca en 0 ms (Optimistic UI) si es Hoy o Ayer
            Button {
                guard store.isSelectedDateEditable else { return }
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                withAnimation(.snappy(duration: 0.16)) {
                    store.toggleActivity(activity.id)
                }
            } label: {
                HStack(spacing: 12) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 7, style: .continuous)
                            .fill(isDone ? Color.neonLime : Color.white.opacity(0.06))
                            .frame(width: 24, height: 24)
                            .overlay(
                                RoundedRectangle(cornerRadius: 7, style: .continuous)
                                    .stroke(isDone ? Color.neonLime : Color.white.opacity(0.22), lineWidth: 1.4)
                            )

                        if isDone {
                            Image(systemName: "checkmark")
                                .font(.system(size: 12, weight: .heavy))
                                .foregroundStyle(.black)
                        }
                    }

                    Text(activity.name)
                        .font(.system(size: 15, weight: .medium))
                        .foregroundStyle(isDone ? Color.neonLime : .white)
                        .multilineTextAlignment(.leading)

                    Spacer()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(!store.isSelectedDateEditable)

            // Botón discreto de Detalle Markdown (SOLO LECTURA)
            if activity.effectiveHasDetail {
                Button {
                    readingActivity = activity
                } label: {
                    Image(systemName: "doc.text.magnifyingglass")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(.white.opacity(0.82))
                        .padding(8)
                        .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 9))
                }
                .buttonStyle(.plain)
            }

            // Botón discreto de Edición / Archivar (separado del visor de lectura)
            Button {
                editingActivity = activity
            } label: {
                Image(systemName: "ellipsis")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundStyle(.white.opacity(0.45))
                    .padding(8)
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(Color.white.opacity(0.045), in: RoundedRectangle(cornerRadius: 13, style: .continuous))
    }

    @ViewBuilder
    private var archivedSection: some View {
        if !store.archivedActivities.isEmpty {
            DisclosureGroup(isExpanded: $showArchivedSection) {
                VStack(spacing: 8) {
                    ForEach(store.archivedActivities) { archived in
                        HStack {
                            Text(archived.name)
                                .font(.system(size: 14))
                                .foregroundStyle(.white.opacity(0.55))
                            Spacer()
                            Button("Reactivar") {
                                store.setActivityArchived(archived.id, isArchived: false)
                            }
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                        }
                        .padding(.vertical, 6)
                    }
                }
                .padding(.top, 8)
            } label: {
                Text("Actividades Archivadas (\(store.archivedActivities.count)) · Historial intacto")
                    .font(.system(size: 12, weight: .medium))
                    .foregroundStyle(.white.opacity(0.5))
            }
            .padding(14)
            .background(Color.white.opacity(0.03), in: RoundedRectangle(cornerRadius: 16))
        }
    }
}
