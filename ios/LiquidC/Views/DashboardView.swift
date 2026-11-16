import SwiftUI

struct DashboardView: View {
    @StateObject private var store = FirestoreManager()
    @StateObject private var wallpaperStore = LocalWallpaperStore()
    @Environment(\.scenePhase) private var scenePhase

    @State private var readingActivity: ActivityItem?
    @State private var editingActivity: ActivityItem?
    @State private var isCreatingNewActivity = false
    @State private var isShowingSettings = false
    @State private var inspectedHistoryDate: Date?
    @State private var isShowingHistoryAlert = false
    @State private var showArchivedSection = false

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

            if store.isLoggedIn {
                ScrollView(.vertical, showsIndicators: false) {
                    VStack(spacing: 16) {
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
                .safeAreaInset(edge: .top, spacing: 0) {
                    LiquidGlassTopBar(
                        store: store,
                        onOpenNewActivity: { isCreatingNewActivity = true },
                        onOpenSettings: { isShowingSettings = true }
                    )
                }
            } else {
                mandatoryLoginOverlay
            }
        }
        .preferredColorScheme(.dark)
        .onChange(of: scenePhase) { _, newPhase in
            if newPhase == .active && store.isLoggedIn {
                store.forceSyncNow()
            }
        }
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

    private var mandatoryLoginOverlay: some View {
        VStack(spacing: 20) {
            HStack(spacing: 9) {
                Circle()
                    .fill(Color.neonLime)
                    .frame(width: 9, height: 9)
                Text("LiquidC")
                    .font(.system(size: 21, weight: .bold, design: .rounded))
                    .foregroundStyle(.white)
            }

            VStack(spacing: 12) {
                HStack(spacing: 10) {
                    SolarIcon(kind: .mail, size: 16, color: .white.opacity(0.6))
                    TextField("Email", text: $loginEmail)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.emailAddress)
                        .foregroundStyle(.white)
                }
                .padding(13)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))

                HStack(spacing: 10) {
                    SolarIcon(kind: .lock, size: 16, color: .white.opacity(0.6))
                    SecureField("Contraseña", text: $loginPassword)
                        .foregroundStyle(.white)
                }
                .padding(13)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))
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
                    .foregroundStyle(.black)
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
                .stroke(Color.white.opacity(0.12), lineWidth: 1)
        )
        .padding(.horizontal, 24)
    }

    @ViewBuilder
    private func categorySection(for category: CategoryItem) -> some View {
        let isFiltered = store.activeCategoryFilterId == category.id
        let items = store.activeActivities(for: category.id)

        VStack(alignment: .leading, spacing: 10) {
            Button {
                UIImpactFeedbackGenerator(style: .rigid).impactOccurred()
                withAnimation(.snappy(duration: 0.2)) {
                    store.toggleCategoryFilter(category.id)
                }
            } label: {
                HStack(spacing: 8) {
                    SolarIcon(
                        kind: SolarIconKind.forCategory(category.id),
                        size: 14,
                        color: isFiltered ? .neonLime : .white.opacity(0.65)
                    )
                    Text(category.name.uppercased())
                        .font(.system(size: 11, weight: .bold))
                        .tracking(0.8)
                        .foregroundStyle(isFiltered ? Color.neonLime : Color.white.opacity(0.65))
                    Spacer()
                }
            }
            .buttonStyle(.plain)

            VStack(spacing: 7) {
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

        HStack(spacing: 8) {
            Button {
                guard store.isSelectedDateEditable else { return }
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                withAnimation(.snappy(duration: 0.15)) {
                    store.toggleActivity(activity.id)
                }
            } label: {
                HStack(spacing: 12) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 6, style: .continuous)
                            .fill(isDone ? Color.neonLime : Color.white.opacity(0.05))
                            .frame(width: 22, height: 22)
                            .overlay(
                                RoundedRectangle(cornerRadius: 6, style: .continuous)
                                    .stroke(isDone ? Color.neonLime : Color.white.opacity(0.20), lineWidth: 1.3)
                            )

                        if isDone {
                            Image(systemName: "checkmark")
                                .font(.system(size: 11, weight: .heavy))
                                .foregroundStyle(.black)
                        }
                    }

                    Text(activity.name)
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(isDone ? Color.neonLime : .white)
                        .multilineTextAlignment(.leading)

                    Spacer()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(!store.isSelectedDateEditable)

            if activity.effectiveHasDetail {
                Button {
                    readingActivity = activity
                } label: {
                    SolarIcon(kind: .documentText, size: 15, color: .neonLime)
                        .padding(7)
                }
                .buttonStyle(.plain)
            }

            Button {
                editingActivity = activity
            } label: {
                SolarIcon(kind: .penSquare, size: 14, color: .white.opacity(0.42))
                    .padding(7)
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
        .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }

    @ViewBuilder
    private var archivedSection: some View {
        if !store.archivedActivities.isEmpty {
            DisclosureGroup(isExpanded: $showArchivedSection) {
                VStack(spacing: 8) {
                    ForEach(store.archivedActivities) { archived in
                        HStack {
                            Text(archived.name)
                                .font(.system(size: 13))
                                .foregroundStyle(.white.opacity(0.55))
                            Spacer()
                            Button("Reactivar") {
                                store.setActivityArchived(archived.id, isArchived: false)
                            }
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundStyle(Color.neonLime)
                        }
                        .padding(.vertical, 5)
                    }
                }
                .padding(.top, 6)
            } label: {
                HStack(spacing: 7) {
                    SolarIcon(kind: .archive, size: 14, color: .white.opacity(0.5))
                    Text("\(store.archivedActivities.count)")
                        .font(.system(size: 12, weight: .medium))
                        .foregroundStyle(.white.opacity(0.5))
                }
            }
            .padding(14)
            .background(Color.white.opacity(0.03), in: RoundedRectangle(cornerRadius: 16))
        }
    }
}
