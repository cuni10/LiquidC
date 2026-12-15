import SwiftUI
import UniformTypeIdentifiers

@MainActor
private final class ScrollDirectionTracker {
    var lastY: CGFloat = 0
    var lastToggleTime: TimeInterval = 0
}

private struct ScrollBarMetrics: Equatable, Sendable {
    let offsetY: CGFloat
    let maxOffsetY: CGFloat
}

struct DashboardView: View {
    @StateObject private var store = FirestoreManager()
    @StateObject private var wallpaperStore = LocalWallpaperStore()
    @Environment(\.scenePhase) private var scenePhase

    @State private var readingActivity: ActivityItem?
    @State private var editingActivity: ActivityItem?
    @State private var isCreatingNewActivity = false
    @State private var preselectedCategoryIdForNew: String? = nil
    @State private var isShowingSettings = false
    @State private var isShowingStats = false
    @State private var isBottomBarCompact = false
    @State private var scrollTracker = ScrollDirectionTracker()
    @State private var inspectedHistoryDate: Date?
    @State private var isShowingHistoryAlert = false

    @State private var loginEmail: String = "cuticraft@gmail.com"
    @State private var loginPassword: String = ""

    var body: some View {
        ZStack {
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
                RadialGradient(
                    colors: [Color.neonLime.opacity(0.10), Color.liquidDeepSurface, Color.liquidBlack],
                    center: .topLeading,
                    startRadius: 20,
                    endRadius: 520
                )
                .ignoresSafeArea()
            }

            Color.liquidBlack
                .opacity(wallpaperStore.dimmingOpacity)
                .ignoresSafeArea()

            if store.isInitialLoading {
                initialLoadingOverlay
                    .transition(.opacity)
            } else if store.isLoggedIn {
                ScrollView(.vertical, showsIndicators: false) {
                    VStack(spacing: 16) {
                        if isShowingStats {
                            StatsDashboardSectionView(store: store)
                        } else {
                            ProgressiveGitHubGridView(store: store) { pastDate in
                                inspectedHistoryDate = pastDate
                                isShowingHistoryAlert = true
                            }

                            ForEach(store.visibleDashboardCategories) { category in
                                categorySection(for: category)
                                    .opacity(store.draggingCategoryId == category.id ? 0.55 : 1.0)
                                    .onDrag {
                                        store.draggingCategoryId = category.id
                                        let provider = LifecycleItemProvider(object: category.id as NSString)
                                        let sourceId = category.id
                                        let storeRef = store
                                        provider.onEnd = {
                                            Task { @MainActor in
                                                storeRef.finishCategoryDrag(expectedSourceId: sourceId)
                                            }
                                        }
                                        return provider
                                    }
                                    .onDrop(
                                        of: [.text],
                                        delegate: CategoryDropDelegate(targetId: category.id, store: store)
                                    )
                            }
                        }
                    }
                    .padding(.horizontal, 16)
                    .padding(.top, isShowingStats ? 12 : 64)
                    .padding(.bottom, 96)
                }
                .simultaneousGesture(
                    DragGesture(minimumDistance: 32, coordinateSpace: .local)
                        .onEnded { value in
                            guard store.draggingCategoryId == nil else { return }
                            let dx = value.translation.width
                            let dy = value.translation.height
                            guard abs(dx) > 60 && abs(dx) > abs(dy) * 1.6 else { return }
                            switchPanelBySwipe(step: dx < 0 ? 1 : -1)
                        }
                )
                .onScrollGeometryChange(for: ScrollBarMetrics.self) { geo in
                    let rawY = (geo.contentOffset.y + geo.contentInsets.top).rounded()
                    let scrollableHeight = max(
                        0,
                        (geo.contentSize.height - geo.containerSize.height + geo.contentInsets.top + geo.contentInsets.bottom).rounded()
                    )
                    return ScrollBarMetrics(offsetY: rawY, maxOffsetY: scrollableHeight)
                } action: { _, metrics in
                    if metrics.maxOffsetY < 60 {
                        if isBottomBarCompact {
                            withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                                isBottomBarCompact = false
                            }
                        }
                        scrollTracker.lastY = 0
                        return
                    }

                    if metrics.offsetY <= 0 {
                        if isBottomBarCompact {
                            withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                                isBottomBarCompact = false
                            }
                        }
                        scrollTracker.lastY = 0
                        return
                    }

                    let bottomGuard = max(0, metrics.maxOffsetY - 26)
                    if metrics.offsetY >= bottomGuard {
                        scrollTracker.lastY = min(metrics.offsetY, metrics.maxOffsetY)
                        return
                    }

                    let delta = metrics.offsetY - scrollTracker.lastY
                    let now = Date().timeIntervalSinceReferenceDate

                    if metrics.offsetY <= 18 {
                        if isBottomBarCompact {
                            withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                                isBottomBarCompact = false
                            }
                            scrollTracker.lastToggleTime = now
                        }
                        scrollTracker.lastY = metrics.offsetY
                    } else if delta > 16 && metrics.offsetY > 40 {
                        if !isBottomBarCompact && (now - scrollTracker.lastToggleTime) > 0.16 {
                            withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                                isBottomBarCompact = true
                            }
                            scrollTracker.lastToggleTime = now
                        }
                        scrollTracker.lastY = metrics.offsetY
                    } else if delta < -22 {
                        if isBottomBarCompact && (now - scrollTracker.lastToggleTime) > 0.16 {
                            withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                                isBottomBarCompact = false
                            }
                            scrollTracker.lastToggleTime = now
                        }
                        scrollTracker.lastY = metrics.offsetY
                    } else if (!isBottomBarCompact && delta < 0) || (isBottomBarCompact && delta > 0) {
                        scrollTracker.lastY = metrics.offsetY
                    }
                }
                .onDrop(of: [.text], isTargeted: nil) { _ in
                    store.finishCategoryDrag()
                    return false
                }
                .overlay(alignment: .top) {
                    let hideTop = isShowingStats || isBottomBarCompact
                    LiquidGlassTopBar(
                        store: store,
                        onOpenNewActivity: {
                            preselectedCategoryIdForNew = nil
                            isCreatingNewActivity = true
                        },
                        onOpenSettings: { isShowingSettings = true }
                    )
                    .offset(y: hideTop ? -84 : 0)
                    .opacity(hideTop ? 0 : 1)
                    .allowsHitTesting(!hideTop)
                    .animation(.spring(response: 0.30, dampingFraction: 0.85), value: hideTop)
                }
                .overlay(alignment: .bottom) {
                    LiquidGlassBottomBar(
                        store: store,
                        isShowingStats: $isShowingStats,
                        isCompact: isBottomBarCompact
                    )
                }
                .transition(.opacity)
            } else {
                mandatoryLoginOverlay
                    .transition(.opacity)
            }
        }
        .animation(.easeInOut(duration: 0.28), value: store.isInitialLoading)
        .preferredColorScheme(.dark)
        .onChange(of: scenePhase) { _, newPhase in
            if newPhase == .active && store.isLoggedIn {
                store.finishCategoryDrag()
                store.syncOnForeground()
            } else if newPhase != .active {
                store.finishCategoryDrag()
            }
        }
        .sheet(item: $readingActivity) { act in
            MarkdownReaderSheet(store: store, activity: act)
        }
        .sheet(item: $editingActivity) { act in
            ActivityEditorSheet(store: store, existingActivity: act)
        }
        .sheet(isPresented: $isCreatingNewActivity) {
            ActivityEditorSheet(
                store: store,
                existingActivity: nil,
                preselectedCategoryId: preselectedCategoryIdForNew
            )
        }
        .sheet(isPresented: $isShowingSettings) {
            AuthSettingsSheet(store: store, wallpaperStore: wallpaperStore)
        }
        .alert(
            inspectedHistoryDate.map { LogicalDateService.isoDateString(from: $0) } ?? "",
            isPresented: $isShowingHistoryAlert
        ) {
            Button("Hoy") {
                store.selectedDate = LogicalDateService.logicalToday(rolloverHour: store.config.dayRolloverHour)
            }
            Button("OK", role: .cancel) {}
        } message: {
            if let date = inspectedHistoryDate {
                let names = store.completedActivityNames(on: date)
                Text(names.isEmpty ? "—" : "• " + names.joined(separator: "\n• "))
            }
        }
    }

    private func switchPanelBySwipe(step: Int) {
        enum PanelSlot: Equatable {
            case all
            case category(String)
            case stats
        }

        var slots: [PanelSlot] = [.all]
        slots.append(contentsOf: store.bottomBarCategories.map { .category($0.id) })
        slots.append(.stats)

        let currentSlot: PanelSlot
        if isShowingStats {
            currentSlot = .stats
        } else if let filterId = store.activeCategoryFilterId {
            currentSlot = .category(filterId)
        } else {
            currentSlot = .all
        }

        guard let currentIdx = slots.firstIndex(of: currentSlot) else { return }
        let nextIdx = max(0, min(slots.count - 1, currentIdx + step))
        guard nextIdx != currentIdx else { return }

        UIImpactFeedbackGenerator(style: .light).impactOccurred()
        withAnimation(.snappy(duration: 0.22)) {
            isBottomBarCompact = false
            switch slots[nextIdx] {
            case .all:
                isShowingStats = false
                store.toggleCategoryFilter(nil)
            case .category(let catId):
                isShowingStats = false
                if store.activeCategoryFilterId != catId {
                    store.toggleCategoryFilter(catId)
                }
            case .stats:
                isShowingStats = true
            }
        }
    }

    private var initialLoadingOverlay: some View {
        VStack(spacing: 18) {
            ZStack {
                Circle()
                    .fill(Color.neonLime.opacity(0.16))
                    .frame(width: 72, height: 72)
                SolarIcon(kind: .widget, size: 28, color: .neonLime, lineWidth: 1.9)
            }
            .glassEffect(.regular, in: .circle)

            HStack(spacing: 10) {
                ProgressView()
                    .progressViewStyle(.circular)
                    .tint(Color.neonLime)
                Text("Cargando datos...")
                    .font(.system(size: 14, weight: .semibold, design: .rounded))
                    .foregroundStyle(Color.onSurface)
            }
            .padding(.horizontal, 18)
            .padding(.vertical, 12)
            .glassEffect(.regular, in: .capsule)
        }
        .padding(28)
    }

    private var mandatoryLoginOverlay: some View {
        VStack(spacing: 20) {
            HStack(spacing: 9) {
                Circle()
                    .fill(Color.neonLime)
                    .frame(width: 9, height: 9)
                Text("LiquidC")
                    .font(.system(size: 21, weight: .bold, design: .rounded))
                    .foregroundStyle(Color.onSurface)
            }

            VStack(spacing: 12) {
                HStack(spacing: 10) {
                    SolarIcon(kind: .mail, size: 16, color: .onSurfaceVariant)
                    TextField("Email", text: $loginEmail)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.emailAddress)
                        .foregroundStyle(Color.onSurface)
                }
                .padding(13)
                .background(Color.surfaceContainerHigh, in: RoundedRectangle(cornerRadius: 12))

                HStack(spacing: 10) {
                    SolarIcon(kind: .lock, size: 16, color: .onSurfaceVariant)
                    SecureField("Contraseña", text: $loginPassword)
                        .foregroundStyle(Color.onSurface)
                }
                .padding(13)
                .background(Color.surfaceContainerHigh, in: RoundedRectangle(cornerRadius: 12))
            }

            if !store.loginErrorText.isEmpty {
                Text(store.loginErrorText)
                    .font(.system(size: 12))
                    .foregroundStyle(.red)
                    .multilineTextAlignment(.center)
            }

            Button {
                Task {
                    await store.login(email: loginEmail, password: loginPassword)
                }
            } label: {
                Text("Conectar")
                    .font(.system(size: 14, weight: .bold))
                    .foregroundStyle(Color.liquidBlack)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 13)
                    .background(Color.neonLime, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
            }
        }
        .padding(26)
        .frame(maxWidth: 340)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .stroke(Color.outlineVariantStroke, lineWidth: 1)
        )
        .padding(.horizontal, 24)
    }

    @ViewBuilder
    private func categorySection(for category: CategoryItem) -> some View {
        let isFiltered = store.activeCategoryFilterId == category.id
        let items = store.activeActivities(for: category.id)

        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Button {
                    UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                    withAnimation(.snappy(duration: 0.2)) {
                        store.toggleCategoryFilter(category.id)
                    }
                } label: {
                    HStack(spacing: 8) {
                        SolarIcon(
                            kind: SolarIconKind.forCategory(category),
                            size: 16,
                            color: isFiltered ? .neonLime : .onSurfaceVariant
                        )
                        Text(category.name.uppercased())
                            .font(.system(size: 12, weight: .bold))
                            .tracking(0.8)
                            .foregroundStyle(isFiltered ? Color.neonLime : Color.onSurfaceVariant)
                    }
                }
                .buttonStyle(.plain)

                Spacer()

                Button {
                    preselectedCategoryIdForNew = category.id
                    isCreatingNewActivity = true
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundStyle(Color.onSurfaceVariant)
                        .frame(width: 28, height: 28)
                        .background(Color.white.opacity(0.06), in: Circle())
                        .overlay(Circle().stroke(Color.outlineVariantStroke, lineWidth: 1))
                }
                .buttonStyle(.plain)
            }

            VStack(spacing: 8) {
                ForEach(items) { activity in
                    activityRow(for: activity)
                }
            }
        }
        .padding(16)
        .background(Color.liquidCardSurface, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .stroke(isFiltered ? Color.neonLime.opacity(0.45) : Color.outlineVariantStroke, lineWidth: 1)
        )
        .contentShape(.dragPreview, RoundedRectangle(cornerRadius: 24, style: .continuous))
    }

    @ViewBuilder
    private func activityRow(for activity: ActivityItem) -> some View {
        let isDone = store.isCompleted(activity.id, on: store.selectedDate)

        HStack(spacing: 10) {
            Button {
                guard store.isSelectedDateEditable else { return }
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                withAnimation(.snappy(duration: 0.15)) {
                    store.toggleActivity(activity.id)
                }
            } label: {
                HStack(spacing: 12) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(isDone ? Color.neonLime : Color.liquidDeepSurface)
                            .frame(width: 28, height: 28)
                            .overlay(
                                RoundedRectangle(cornerRadius: 8, style: .continuous)
                                    .stroke(isDone ? Color.neonLime : Color.outlineStroke, lineWidth: 1)
                            )

                        if isDone {
                            Image(systemName: "checkmark")
                                .font(.system(size: 13, weight: .heavy))
                                .foregroundStyle(Color.liquidBlack)
                        }
                    }

                    Text(activity.name)
                        .font(.system(size: 15, weight: .medium))
                        .foregroundStyle(isDone ? Color.neonLime : Color.onSurface)
                        .multilineTextAlignment(.leading)

                    Spacer()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(!store.isSelectedDateEditable)

            HStack(spacing: 6) {
                if activity.effectiveHasDetail {
                    Button {
                        readingActivity = activity
                    } label: {
                        SolarIcon(kind: .documentText, size: 15, color: .neonLime)
                            .frame(width: 32, height: 32)
                            .background(Color.white.opacity(0.06), in: Circle())
                            .overlay(Circle().stroke(Color.outlineVariantStroke, lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                }

                Button {
                    editingActivity = activity
                } label: {
                    SolarIcon(kind: .penSquare, size: 14, color: .onSurfaceVariant)
                        .frame(width: 32, height: 32)
                        .background(Color.white.opacity(0.06), in: Circle())
                        .overlay(Circle().stroke(Color.outlineVariantStroke, lineWidth: 1))
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 12)
        .background(Color.surfaceContainerHigh, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .stroke(Color.outlineVariantStroke.opacity(0.6), lineWidth: 1)
        )
    }
}

private final class LifecycleItemProvider: NSItemProvider {
    var onEnd: (@Sendable () -> Void)?

    deinit {
        onEnd?()
    }
}

private struct CategoryDropDelegate: DropDelegate {
    let targetId: String
    let store: FirestoreManager

    func dropEntered(info: DropInfo) {
        let target = targetId
        let storeRef = store
        Task { @MainActor in
            guard let source = storeRef.draggingCategoryId, source != target else { return }
            withAnimation(.snappy(duration: 0.22)) {
                storeRef.moveCategory(fromId: source, toId: target)
            }
        }
    }

    func dropUpdated(info: DropInfo) -> DropProposal? {
        DropProposal(operation: .move)
    }

    func performDrop(info: DropInfo) -> Bool {
        let storeRef = store
        Task { @MainActor in
            storeRef.finishCategoryDrag()
        }
        return true
    }
}

