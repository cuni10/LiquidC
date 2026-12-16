import SwiftUI
import UniformTypeIdentifiers

private enum DashboardPage: String, Hashable, Sendable {
    case main
    case stats
}

@MainActor
private final class BarScrollController: ObservableObject {
    static let maxHideOffset: CGFloat = 76

    @Published var topBarOffset: CGFloat = 0
    @Published var isBottomBarCompact: Bool = false

    private var lastY: CGFloat = 0
    private var lastCompactToggleTime: TimeInterval = 0

    func resetToVisible(animated: Bool = true) {
        lastY = 0
        let apply = {
            self.topBarOffset = 0
            self.isBottomBarCompact = false
        }
        if animated {
            withAnimation(.spring(response: 0.28, dampingFraction: 0.86)) { apply() }
        } else {
            apply()
        }
    }

    func handleScroll(_ metrics: ScrollBarMetrics) {
        if !metrics.isScrollable {
            if topBarOffset != 0 || isBottomBarCompact {
                resetToVisible(animated: true)
            }
            lastY = 0
            return
        }

        if metrics.offsetY <= 0 {
            if topBarOffset != 0 {
                topBarOffset = 0
            }
            if isBottomBarCompact {
                withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                    isBottomBarCompact = false
                }
            }
            lastY = 0
            return
        }

        if metrics.remainingToBottom <= 44 {
            if metrics.offsetY > lastY {
                let dy = metrics.offsetY - lastY
                let nextTop = max(-Self.maxHideOffset, topBarOffset - dy)
                if abs(nextTop - topBarOffset) >= 0.5 {
                    topBarOffset = nextTop
                }
            }
            lastY = max(lastY, metrics.offsetY)
            return
        }

        let dy = metrics.offsetY - lastY
        lastY = metrics.offsetY
        guard abs(dy) >= 0.5 else { return }

        // Seguimiento 1:1 estilo Instagram: al bajar queda arriba y desaparece; al subir vuelve suave
        let nextTop = min(0, max(-Self.maxHideOffset, topBarOffset - dy))
        if abs(nextTop - topBarOffset) >= 0.5 {
            topBarOffset = nextTop
        }

        let now = Date().timeIntervalSinceReferenceDate
        if metrics.offsetY <= 18 {
            if isBottomBarCompact {
                withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                    isBottomBarCompact = false
                }
                lastCompactToggleTime = now
            }
        } else if dy > 6 && nextTop <= -Self.maxHideOffset + 12 && metrics.offsetY > 40 {
            if !isBottomBarCompact && (now - lastCompactToggleTime) > 0.16 {
                withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                    isBottomBarCompact = true
                }
                lastCompactToggleTime = now
            }
        } else if dy < -6 && nextTop >= -24 {
            if isBottomBarCompact && (now - lastCompactToggleTime) > 0.16 {
                withAnimation(.spring(response: 0.30, dampingFraction: 0.84)) {
                    isBottomBarCompact = false
                }
                lastCompactToggleTime = now
            }
        }
    }

    func handleScrollIdle(isScrolling: Bool) {
        guard !isScrolling else { return }
        guard topBarOffset < 0 && topBarOffset > -Self.maxHideOffset else { return }
        if lastY < Self.maxHideOffset {
            topBarOffset = -lastY
            return
        }
        let target: CGFloat = topBarOffset > -Self.maxHideOffset * 0.5 ? 0 : -Self.maxHideOffset
        withAnimation(.spring(response: 0.24, dampingFraction: 0.88)) {
            topBarOffset = target
        }
    }
}

private struct ScrollBarMetrics: Equatable, Sendable {
    let offsetY: CGFloat
    let remainingToBottom: CGFloat
    let isScrollable: Bool
}

private struct TopBarOverlayHost: View {
    @ObservedObject var store: FirestoreManager
    @ObservedObject var barScroll: BarScrollController
    let isShowingStats: Bool
    let onOpenNewActivity: () -> Void
    let onOpenSettings: () -> Void

    var body: some View {
        let offsetY = isShowingStats ? -BarScrollController.maxHideOffset - 12 : barScroll.topBarOffset
        let progress = isShowingStats ? 0.0 : max(0.0, min(1.0, 1.0 + (barScroll.topBarOffset / 58.0)))

        LiquidGlassTopBar(
            store: store,
            onOpenNewActivity: onOpenNewActivity,
            onOpenSettings: onOpenSettings
        )
        .offset(y: offsetY)
        .opacity(progress)
        .allowsHitTesting(!isShowingStats && barScroll.topBarOffset > -28)
        .animation(.spring(response: 0.28, dampingFraction: 0.86), value: isShowingStats)
    }
}

private struct BottomBarOverlayHost: View {
    @ObservedObject var store: FirestoreManager
    @ObservedObject var barScroll: BarScrollController
    @Binding var isShowingStats: Bool

    var body: some View {
        LiquidGlassBottomBar(
            store: store,
            isShowingStats: $isShowingStats,
            isCompact: isShowingStats ? false : barScroll.isBottomBarCompact
        )
    }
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
    @State private var activePage: DashboardPage? = .main
    @StateObject private var barScroll = BarScrollController()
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
                let isStatsBinding = Binding<Bool>(
                    get: { activePage == .stats },
                    set: { wantStats in
                        withAnimation(.snappy(duration: 0.24)) {
                            activePage = wantStats ? .stats : .main
                        }
                    }
                )

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 0) {
                        mainActivityPage
                            .containerRelativeFrame(.horizontal)
                            .id(DashboardPage.main)

                        statsPage
                            .containerRelativeFrame(.horizontal)
                            .id(DashboardPage.stats)
                    }
                    .scrollTargetLayout()
                }
                .scrollTargetBehavior(.paging)
                .scrollPosition(id: $activePage)
                .scrollBounceBehavior(.basedOnSize, axes: .horizontal)
                .scrollDisabled(store.draggingCategoryId != nil)
                .onChange(of: activePage) { _, _ in
                    barScroll.resetToVisible(animated: true)
                }
                .overlay(alignment: .top) {
                    TopBarOverlayHost(
                        store: store,
                        barScroll: barScroll,
                        isShowingStats: activePage == .stats,
                        onOpenNewActivity: {
                            preselectedCategoryIdForNew = nil
                            isCreatingNewActivity = true
                        },
                        onOpenSettings: { isShowingSettings = true }
                    )
                }
                .overlay(alignment: .bottom) {
                    BottomBarOverlayHost(
                        store: store,
                        barScroll: barScroll,
                        isShowingStats: isStatsBinding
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

    private var mainActivityPage: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: 16) {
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
            .padding(.horizontal, 16)
            .padding(.top, 78)
            .padding(.bottom, 96)
        }
        .onScrollGeometryChange(for: ScrollBarMetrics.self) { geo in
            let rawY = (geo.contentOffset.y + geo.contentInsets.top).rounded()
            let remaining = (geo.contentSize.height - geo.visibleRect.maxY).rounded()
            let canScroll = (geo.contentSize.height - geo.visibleRect.height) > 60
            return ScrollBarMetrics(offsetY: rawY, remainingToBottom: remaining, isScrollable: canScroll)
        } action: { _, metrics in
            barScroll.handleScroll(metrics)
        }
        .onScrollPhaseChange { _, newPhase in
            barScroll.handleScrollIdle(isScrolling: newPhase.isScrolling)
        }
        .onDrop(of: [.text], isTargeted: nil) { _ in
            store.finishCategoryDrag()
            return false
        }
    }

    private var statsPage: some View {
        ScrollView(.vertical, showsIndicators: false) {
            StatsDashboardSectionView(store: store)
                .padding(.horizontal, 16)
                .padding(.top, 14)
                .padding(.bottom, 96)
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
                        .foregroundStyle(Color.neonLime.opacity(0.90))
                        .frame(width: 28, height: 28)
                        .background(Color.neonLime.opacity(0.11), in: Circle())
                        .overlay(Circle().stroke(Color.neonLime.opacity(0.26), lineWidth: 1))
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

