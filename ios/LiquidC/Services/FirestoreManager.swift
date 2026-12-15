import Foundation
import SwiftUI

/// Motor de sincronización Cloud Firestore v3 (iOS 26 ↔ Windows 11):
/// - Versioned Delta Sync: consulta únicamente 1 documento (users/{uid}/config/main) cada 8 s en primer plano
///   y al volver al foco para detectar cambios en toggles, categorías, íconos, orden, actividades y barra inferior.
/// - Atomicidad en documents:commit: agrupa mutaciones + incremento de revisión (*Rev) en 1 solo POST sin repetir
///   fieldPath dentro del mismo Write.
/// - Colas persistentes en disco (pendingToggles + offlineMutations) y backoff independiente entre Reads y Writes.
@MainActor
final class FirestoreManager: ObservableObject {
    static let sessionVersionKey = "liquidc.session.version.v2"
    static let currentSessionVersion = "v2_manual_auth"
    static let projectId = "liquidc-cuni"
    static let apiKey = "AIzaSyDOK-AFdV2ao-YAN7IpCwNVAFrCEHfkPu0"
    static let storageBucket = "liquidc-cuni.firebasestorage.app"

    @Published var isInitialLoading: Bool = true
    @Published var isLoggedIn: Bool = false
    @Published var loginErrorText: String = ""
    @Published var isOnline: Bool = false
    @Published var syncStatusText: String = "iOS · 0ms"
    @Published var currentUserEmail: String = "cuticraft@gmail.com"

    @Published var config: UserConfig
    @Published var categories: [CategoryItem]
    @Published var activities: [ActivityItem]
    @Published var monthlyLogs: [String: MonthlyActivityLog]

    @Published var selectedDate: Date
    @Published var activeCategoryFilterId: String? = nil
    @Published var bottomBarCategoryIds: [String]? = nil
    @Published var draggingCategoryId: String? = nil

    private struct PendingToggleEntry: Codable, Sendable {
        let yearMonth: String
        let dayKey: String
        let activityId: String
        let isCompleted: Bool
        let epoch: Int
    }

    private enum StructuralMutationKind: String, Codable, Sendable {
        case upsertCategory
        case upsertActivity
        case updateConfig
        case deleteCategory
        case deleteActivity
        case replaceMonthLog
    }

    private struct PendingStructuralMutation: Codable, Sendable {
        let kind: StructuralMutationKind
        var categoryPayload: CategoryItem?
        var activityPayload: ActivityItem?
        var configPayload: UserConfig?
        var targetId: String? = nil
        var monthLogPayload: MonthlyActivityLog? = nil
    }

    private var pendingToggles: [String: PendingToggleEntry] = [:]
    private var pendingStructural: [PendingStructuralMutation] = []
    private var syncedLogsRev: String = ""
    private var syncedCategoriesRev: String = ""
    private var syncedActivitiesRev: String = ""
    private var syncedConfigRev: String = ""

    private var hasPendingCategoryOrderChange: Bool = false
    private var mutationEpoch: Int = 0
    private var inFlightWrites: Int = 0
    private var lastLocalMutationAt: Date = .distantPast
    private var lastDeltaCheckAt: Date = .distantPast
    private var lastLegacyLogPullAt: Date = .distantPast
    private var lastLegacyMetaPullAt: Date = .distantPast
    private var readBackoffUntil: Date = .distantPast
    private var writeBackoffUntil: Date = .distantPast
    private var debounceTask: Task<Void, Never>?

    private var currentIdToken: String?
    private var currentUid: String?
    private var tokenExpiresAt: Date = .distantPast
    private var pollTask: Task<Void, Never>?
    private let localCacheURL: URL
    private let pendingTogglesURL: URL
    private let offlineMutationsURL: URL

    private let refreshTokenKey = "liquidc.auth.refreshToken.v2"
    private let uidKey = "liquidc.auth.uid.v2"
    private let emailKey = "liquidc.auth.email.v2"
    private let bottomBarIdsKey = "liquidc.ui.bottomBarCategoryIds.v1"

    init() {
        let docs = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        self.localCacheURL = docs.appendingPathComponent("liquidc_local_snapshot_v2.json")
        self.pendingTogglesURL = docs.appendingPathComponent("liquidc_pending_toggles_v2.json")
        self.offlineMutationsURL = docs.appendingPathComponent("liquidc_offline_mutations_v2.json")

        let today = LogicalDateService.logicalToday()
        self.selectedDate = today
        let initialBar = UserDefaults.standard.stringArray(forKey: bottomBarIdsKey)
        self.bottomBarCategoryIds = initialBar
        self.config = UserConfig(
            firstUseDate: LogicalDateService.isoDateString(from: today),
            dayRolloverHour: LogicalDateService.defaultRolloverHour,
            sidebarCategoryIds: initialBar,
            updatedAt: ISO8601DateFormatter().string(from: Date())
        )
        self.categories = InitialSeedData.defaultCategories
        self.activities = InitialSeedData.defaultActivities
        self.monthlyLogs = [:]

        Task {
            await initializeSessionOrReset()
        }
    }

    var isSelectedDateEditable: Bool {
        LogicalDateService.isEditable(selectedDate, rolloverHour: config.dayRolloverHour)
    }

    var activeCategories: [CategoryItem] {
        categories.filter { !$0.isArchived }.sorted { $0.order < $1.order }
    }

    var archivedCategories: [CategoryItem] {
        categories.filter(\.isArchived).sorted { $0.order < $1.order }
    }

    var visibleDashboardCategories: [CategoryItem] {
        let all = activeCategories
        if let filterId = activeCategoryFilterId {
            return all.filter { $0.id == filterId }
        }
        return all
    }

    static let maxBottomBarCategories = 3

    var bottomBarCategories: [CategoryItem] {
        let all = activeCategories
        let configured = config.sidebarCategoryIds ?? bottomBarCategoryIds
        guard let configured else {
            return Array(all.prefix(Self.maxBottomBarCategories))
        }
        let allowed = Set(configured)
        return Array(all.filter { allowed.contains($0.id) }.prefix(Self.maxBottomBarCategories))
    }

    func isCategoryInBottomBar(_ categoryId: String) -> Bool {
        let configured = config.sidebarCategoryIds ?? bottomBarCategoryIds
        guard let configured else {
            return bottomBarCategories.contains { $0.id == categoryId }
        }
        return configured.contains(categoryId)
    }

    var bottomBarEnabledCount: Int {
        let activeIds = Set(activeCategories.map(\.id))
        let configured = config.sidebarCategoryIds ?? bottomBarCategoryIds
        guard let configured else {
            return min(activeCategories.count, Self.maxBottomBarCategories)
        }
        return configured.filter { activeIds.contains($0) }.count
    }

    func toggleBottomBarCategory(_ categoryId: String) {
        var current = config.sidebarCategoryIds ?? bottomBarCategoryIds ?? Array(activeCategories.prefix(Self.maxBottomBarCategories).map(\.id))
        let activeIds = Set(activeCategories.map(\.id))
        if let idx = current.firstIndex(of: categoryId) {
            current.remove(at: idx)
        } else {
            let currentActiveCount = current.filter { activeIds.contains($0) }.count
            guard currentActiveCount < Self.maxBottomBarCategories else { return }
            current.append(categoryId)
        }
        bottomBarCategoryIds = current
        config.sidebarCategoryIds = current
        config.updatedAt = ISO8601DateFormatter().string(from: Date())
        UserDefaults.standard.set(current, forKey: bottomBarIdsKey)

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .updateConfig, configPayload: config))
    }

    var archivedActivities: [ActivityItem] {
        activities.filter { $0.isArchived }.sorted { $0.name < $1.name }
    }

    struct ActivityStatEntry: Identifiable, Sendable {
        let id: String
        let name: String
        let categoryName: String
        let iconKind: SolarIconKind
        let count: Int
        let ratio: Double
    }

    func activityStatsForWeek(weekOffset: Int) -> (
        items: [ActivityStatEntry],
        totalCompletions: Int,
        activeDays: Int,
        totalDays: Int,
        topName: String,
        title: String,
        subtitle: String
    ) {
        var cal = Calendar(identifier: .iso8601)
        cal.timeZone = .current
        cal.firstWeekday = 2

        let today = LogicalDateService.logicalToday(rolloverHour: config.dayRolloverHour)
        let currentMonday = LogicalDateService.startOfWeekMonday(for: today)
        let targetMonday = cal.date(byAdding: .day, value: weekOffset * 7, to: currentMonday) ?? currentMonday
        let targetSunday = cal.date(byAdding: .day, value: 6, to: targetMonday) ?? targetMonday

        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "es_ES")
        fmt.dateFormat = "d MMM"
        let startStr = fmt.string(from: targetMonday).replacingOccurrences(of: ".", with: "")
        let endStr = fmt.string(from: targetSunday).replacingOccurrences(of: ".", with: "")
        let title = "\(startStr) – \(endStr)"
        let subtitle = weekOffset == 0 ? "Semana actual (Lun – Dom)" : "Semana calendario (Lun – Dom)"

        return computeActivityStats(
            startDate: targetMonday,
            daysCount: 7,
            calendar: cal,
            title: title,
            subtitle: subtitle
        )
    }

    func activityStatsForMonth(monthOffset: Int) -> (
        items: [ActivityStatEntry],
        totalCompletions: Int,
        activeDays: Int,
        totalDays: Int,
        topName: String,
        title: String,
        subtitle: String
    ) {
        var cal = Calendar(identifier: .iso8601)
        cal.timeZone = .current
        cal.firstWeekday = 2

        let today = LogicalDateService.logicalToday(rolloverHour: config.dayRolloverHour)
        let comps = cal.dateComponents([.year, .month], from: today)
        let firstOfCurrent = cal.date(from: comps) ?? today
        let firstOfTarget = cal.date(byAdding: .month, value: monthOffset, to: firstOfCurrent) ?? firstOfCurrent
        let daysInMonth = cal.range(of: .day, in: .month, for: firstOfTarget)?.count ?? 30

        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "es_ES")
        fmt.dateFormat = "MMMM yyyy"
        let rawTitle = fmt.string(from: firstOfTarget)
        let title = rawTitle.prefix(1).uppercased() + rawTitle.dropFirst()
        let subtitle = monthOffset == 0 ? "Mes actual (1 – \(daysInMonth))" : "Mes calendario (1 – \(daysInMonth))"

        return computeActivityStats(
            startDate: firstOfTarget,
            daysCount: daysInMonth,
            calendar: cal,
            title: title,
            subtitle: subtitle
        )
    }

    private func computeActivityStats(
        startDate: Date,
        daysCount: Int,
        calendar: Calendar,
        title: String,
        subtitle: String
    ) -> (
        items: [ActivityStatEntry],
        totalCompletions: Int,
        activeDays: Int,
        totalDays: Int,
        topName: String,
        title: String,
        subtitle: String
    ) {
        let activeActs = activities.filter { !$0.isArchived }.sorted { $0.order < $1.order }
        let catMap = Dictionary(uniqueKeysWithValues: categories.map { ($0.id, $0) })

        var counts: [String: Int] = [:]
        for act in activeActs {
            counts[act.id] = 0
        }

        var totalCompletions = 0
        var activeDays = 0

        for offset in 0..<max(1, daysCount) {
            guard let date = calendar.date(byAdding: .day, value: offset, to: startDate) else { continue }
            let ym = LogicalDateService.yearMonthKey(from: date)
            let dk = LogicalDateService.dayKey(from: date)
            let ids = monthlyLogs[ym]?.days[dk] ?? []
            var dayHits = 0
            for id in ids where counts[id] != nil {
                counts[id, default: 0] += 1
                totalCompletions += 1
                dayHits += 1
            }
            if dayHits > 0 {
                activeDays += 1
            }
        }

        let maxCount = counts.values.max() ?? 0
        let entries: [ActivityStatEntry] = activeActs.map { act in
            let cat = catMap[act.categoryId]
            let count = counts[act.id] ?? 0
            return ActivityStatEntry(
                id: act.id,
                name: act.name,
                categoryName: cat?.name ?? "General",
                iconKind: cat.map { SolarIconKind.forCategory($0) } ?? .widget,
                count: count,
                ratio: maxCount > 0 ? Double(count) / Double(maxCount) : 0
            )
        }
        .sorted {
            if $0.count != $1.count { return $0.count > $1.count }
            return $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending
        }

        let topName = entries.first(where: { $0.count > 0 })?.name ?? "—"
        return (entries, totalCompletions, activeDays, daysCount, topName, title, subtitle)
    }

    func activeActivities(for categoryId: String) -> [ActivityItem] {
        activities
            .filter { $0.categoryId == categoryId && !$0.isArchived }
            .sorted { $0.order < $1.order }
    }

    func isCompleted(_ activityId: String, on date: Date) -> Bool {
        let ym = LogicalDateService.yearMonthKey(from: date)
        let dk = LogicalDateService.dayKey(from: date)
        return monthlyLogs[ym]?.days[dk]?.contains(activityId) ?? false
    }

    func completedCount(on date: Date) -> Int {
        let ym = LogicalDateService.yearMonthKey(from: date)
        let dk = LogicalDateService.dayKey(from: date)
        guard let ids = monthlyLogs[ym]?.days[dk], !ids.isEmpty else { return 0 }

        guard let filterCatId = activeCategoryFilterId else {
            return ids.count
        }
        let validIds = Set(activities.filter { $0.categoryId == filterCatId }.map(\.id))
        return ids.filter { validIds.contains($0) }.count
    }

    func completedActivityNames(on date: Date) -> [String] {
        let ym = LogicalDateService.yearMonthKey(from: date)
        let dk = LogicalDateService.dayKey(from: date)
        guard let ids = monthlyLogs[ym]?.days[dk] else { return [] }
        return ids.map { id in
            activities.first(where: { $0.id == id })?.name ?? id
        }
    }

    func toggleCategoryFilter(_ categoryId: String?) {
        if activeCategoryFilterId == categoryId {
            activeCategoryFilterId = nil
        } else {
            activeCategoryFilterId = categoryId
        }
    }

    private func initializeSessionOrReset() async {
        defer { isInitialLoading = false }

        let savedVersion = UserDefaults.standard.string(forKey: Self.sessionVersionKey)
        guard savedVersion == Self.currentSessionVersion,
              let savedRefresh = UserDefaults.standard.string(forKey: refreshTokenKey),
              !savedRefresh.isEmpty else {
            resetLocalDatabaseToSeed()
            isLoggedIn = false
            return
        }

        if let savedEmail = UserDefaults.standard.string(forKey: emailKey), !savedEmail.isEmpty {
            currentUserEmail = savedEmail
        }

        loadLocalSnapshot()
        loadPendingTogglesFromDisk()
        loadOfflineMutationsFromDisk()

        let ok = await refreshIdToken(using: savedRefresh)
        if ok {
            isLoggedIn = true
            await flushCoalescedToggles()
            await flushStructuralMutations()
            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
            startWatchdogLoop()
        } else {
            resetLocalDatabaseToSeed()
            isLoggedIn = false
        }
    }

    func login(email: String, password: String) async {
        loginErrorText = ""
        let cleanEmail = email.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanEmail.isEmpty, !password.isEmpty else {
            loginErrorText = "Ingresá email y contraseña."
            return
        }

        do {
            let signInURL = URL(string: "https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=\(Self.apiKey)")!
            let signUpURL = URL(string: "https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=\(Self.apiKey)")!
            let payload: [String: Any] = [
                "email": cleanEmail,
                "password": password,
                "returnSecureToken": true
            ]
            let bodyData = try JSONSerialization.data(withJSONObject: payload)

            var req = URLRequest(url: signInURL)
            req.httpMethod = "POST"
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = bodyData

            var (data, resp) = try await URLSession.shared.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode != 200 {
                var upReq = URLRequest(url: signUpURL)
                upReq.httpMethod = "POST"
                upReq.setValue("application/json", forHTTPHeaderField: "Content-Type")
                upReq.httpBody = bodyData
                (data, resp) = try await URLSession.shared.data(for: upReq)
            }

            guard let http = resp as? HTTPURLResponse, http.statusCode == 200,
                  let json = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let idToken = json["idToken"] as? String,
                  let refreshToken = json["refreshToken"] as? String,
                  let localId = json["localId"] as? String else {
                loginErrorText = "Credenciales inválidas."
                return
            }

            self.currentIdToken = idToken
            self.currentUid = localId
            self.currentUserEmail = cleanEmail
            self.tokenExpiresAt = Date().addingTimeInterval(3300)

            UserDefaults.standard.set(Self.currentSessionVersion, forKey: Self.sessionVersionKey)
            UserDefaults.standard.set(refreshToken, forKey: refreshTokenKey)
            UserDefaults.standard.set(localId, forKey: uidKey)
            UserDefaults.standard.set(cleanEmail, forKey: emailKey)

            resetLocalDatabaseToSeed()
            self.isInitialLoading = true
            self.isLoggedIn = true

            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
            self.isInitialLoading = false
            startWatchdogLoop()
        } catch {
            loginErrorText = error.localizedDescription
        }
    }

    func logoutAndReset() {
        debounceTask?.cancel()
        pollTask?.cancel()
        pollTask = nil
        pendingToggles.removeAll()
        pendingStructural.removeAll()
        currentIdToken = nil
        currentUid = nil
        isOnline = false
        syncStatusText = "Offline"

        UserDefaults.standard.removeObject(forKey: Self.sessionVersionKey)
        UserDefaults.standard.removeObject(forKey: refreshTokenKey)
        UserDefaults.standard.removeObject(forKey: uidKey)

        resetLocalDatabaseToSeed()
        isLoggedIn = false
    }

    private func resetLocalDatabaseToSeed() {
        try? FileManager.default.removeItem(at: localCacheURL)
        try? FileManager.default.removeItem(at: pendingTogglesURL)
        try? FileManager.default.removeItem(at: offlineMutationsURL)
        pendingToggles.removeAll()
        pendingStructural.removeAll()
        syncedLogsRev = ""
        syncedCategoriesRev = ""
        syncedActivitiesRev = ""
        syncedConfigRev = ""
        readBackoffUntil = .distantPast
        writeBackoffUntil = .distantPast

        let today = LogicalDateService.logicalToday()
        self.selectedDate = today
        self.config = UserConfig(
            firstUseDate: LogicalDateService.isoDateString(from: today),
            dayRolloverHour: LogicalDateService.defaultRolloverHour,
            sidebarCategoryIds: bottomBarCategoryIds,
            updatedAt: ISO8601DateFormatter().string(from: Date())
        )
        self.categories = InitialSeedData.defaultCategories
        self.activities = InitialSeedData.defaultActivities
        self.monthlyLogs = [:]
        saveLocalSnapshot()
    }

    // MARK: - Toggle Diario con Coalescencia (350 ms Debounce + Respaldo en Disco + Atomic Commit)
    func toggleActivity(_ activityId: String) {
        guard isSelectedDateEditable else { return }

        let ym = LogicalDateService.yearMonthKey(from: selectedDate)
        let dk = LogicalDateService.dayKey(from: selectedDate)

        var log = monthlyLogs[ym] ?? MonthlyActivityLog(
            yearMonth: ym,
            days: [:],
            updatedAt: ISO8601DateFormatter().string(from: Date())
        )
        var dayArray = log.days[dk] ?? []

        let isNowCompleted: Bool
        if let idx = dayArray.firstIndex(of: activityId) {
            dayArray.remove(at: idx)
            isNowCompleted = false
        } else {
            dayArray.append(activityId)
            isNowCompleted = true
        }

        log.days[dk] = dayArray
        log.updatedAt = ISO8601DateFormatter().string(from: Date())
        monthlyLogs[ym] = log
        saveLocalSnapshot()

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        let key = "\(ym):\(dk):\(activityId)"
        pendingToggles[key] = PendingToggleEntry(
            yearMonth: ym,
            dayKey: dk,
            activityId: activityId,
            isCompleted: isNowCompleted,
            epoch: mutationEpoch
        )
        savePendingTogglesToDisk()

        debounceTask?.cancel()
        debounceTask = Task { @MainActor in
            try? await Task.sleep(nanoseconds: 350_000_000)
            if Task.isCancelled { return }
            await flushCoalescedToggles()
        }
    }

    func syncOnForeground() {
        Task { @MainActor in
            await flushCoalescedToggles()
            await flushStructuralMutations()
            guard Date() >= readBackoffUntil,
                  Date().timeIntervalSince(lastDeltaCheckAt) >= 1.5 else {
                return
            }
            await checkRemoteDelta()
        }
    }

    func forceSyncNow() {
        readBackoffUntil = .distantPast
        writeBackoffUntil = .distantPast
        Task { @MainActor in
            await flushCoalescedToggles()
            await flushStructuralMutations()
            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
        }
    }

    private func flushCoalescedToggles() async {
        guard !pendingToggles.isEmpty, Date() >= writeBackoffUntil else { return }
        inFlightWrites += 1
        defer { inFlightWrites -= 1 }

        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let snapshotEntries = pendingToggles
        let groupedByMonth = Dictionary(grouping: snapshotEntries.values, by: \.yearMonth)
        let baseDocs = "projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"
        let commitURL = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents:commit")!
        let newLogsRev = generateRevisionStamp()
        let nowIso = ISO8601DateFormatter().string(from: Date())

        var writes: [[String: Any]] = []

        for (ym, entries) in groupedByMonth {
            let docId = "logs_\(ym.replacingOccurrences(of: "-", with: "_"))"
            let docName = "\(baseDocs)/activity_logs/\(docId)"

            var primaryTransforms: [[String: Any]] = []
            var overflowTransforms: [[String: Any]] = []
            let groupedByDay = Dictionary(grouping: entries, by: \.dayKey)

            for (dk, dayEntries) in groupedByDay {
                let fieldPath = "days.`\(dk)`"
                let toAdd = Array(Set(dayEntries.filter(\.isCompleted).map(\.activityId)))
                let toRemove = Array(Set(dayEntries.filter { !$0.isCompleted }.map(\.activityId)))

                if !toAdd.isEmpty {
                    primaryTransforms.append([
                        "fieldPath": fieldPath,
                        "appendMissingElements": [
                            "values": toAdd.map { ["stringValue": $0] }
                        ]
                    ])
                }
                if !toRemove.isEmpty {
                    let removeTransform: [String: Any] = [
                        "fieldPath": fieldPath,
                        "removeAllFromArray": [
                            "values": toRemove.map { ["stringValue": $0] }
                        ]
                    ]
                    if !toAdd.isEmpty {
                        overflowTransforms.append(removeTransform)
                    } else {
                        primaryTransforms.append(removeTransform)
                    }
                }
            }

            if !primaryTransforms.isEmpty {
                writes.append([
                    "update": [
                        "name": docName,
                        "fields": [
                            "yearMonth": ["stringValue": ym],
                            "lastModifiedBy": ["stringValue": "iOS"],
                            "updatedAt": ["stringValue": nowIso]
                        ]
                    ],
                    "updateMask": [
                        "fieldPaths": ["yearMonth", "lastModifiedBy", "updatedAt"]
                    ],
                    "updateTransforms": primaryTransforms
                ])
            }

            if !overflowTransforms.isEmpty {
                writes.append([
                    "transform": [
                        "document": docName,
                        "fieldTransforms": overflowTransforms
                    ]
                ])
            }
        }

        guard !writes.isEmpty else { return }

        writes.append([
            "update": [
                "name": "\(baseDocs)/config/main",
                "fields": [
                    "logsRev": ["stringValue": newLogsRev],
                    "lastModifiedBy": ["stringValue": "iOS"],
                    "updatedAt": ["stringValue": nowIso]
                ]
            ],
            "updateMask": [
                "fieldPaths": ["logsRev", "lastModifiedBy", "updatedAt"]
            ]
        ])

        let start = Date()
        do {
            _ = try await sendWriteJSON(url: commitURL, method: "POST", token: token, payload: ["writes": writes])
            let ms = Int(Date().timeIntervalSince(start) * 1000)
            lastLocalMutationAt = Date()

            for entry in snapshotEntries.values {
                let k = "\(entry.yearMonth):\(entry.dayKey):\(entry.activityId)"
                if let current = pendingToggles[k], current.epoch == entry.epoch {
                    pendingToggles.removeValue(forKey: k)
                }
            }
            savePendingTogglesToDisk()

            config.logsRev = newLogsRev
            syncedLogsRev = newLogsRev
            saveLocalSnapshot()

            isOnline = true
            syncStatusText = "iOS · \(ms)ms"
        } catch {
            isOnline = false
            syncStatusText = "Offline"
        }
    }

    // MARK: - ABM de Actividades, Categorías, Íconos, Orden y Config en Cola Persistente
    func saveActivity(
        existingId: String?,
        name: String,
        categoryId: String,
        markdownContent: String,
        attachments: [AttachmentItem]
    ) {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        let nowISO = ISO8601DateFormatter().string(from: Date())
        let hasDetail = !markdownContent.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || !attachments.isEmpty

        let target: ActivityItem
        if let existingId, let idx = activities.firstIndex(where: { $0.id == existingId }) {
            var updated = activities[idx]
            updated.name = trimmed
            updated.categoryId = categoryId
            updated.markdownContent = markdownContent
            updated.attachments = attachments
            updated.hasDetail = hasDetail
            activities[idx] = updated
            target = updated
        } else {
            let nextOrder = (activities.filter { $0.categoryId == categoryId }.map(\.order).max() ?? 0) + 1
            let newItem = ActivityItem(
                id: "act_\(UUID().uuidString.prefix(10).lowercased())",
                categoryId: categoryId,
                name: trimmed,
                order: nextOrder,
                hasDetail: hasDetail,
                markdownContent: markdownContent,
                attachments: attachments,
                isArchived: false,
                createdAt: nowISO,
                archivedAt: nil
            )
            activities.append(newItem)
            target = newItem
        }

        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .upsertActivity, activityPayload: target))
    }

    func setActivityArchived(_ activityId: String, isArchived: Bool) {
        guard let idx = activities.firstIndex(where: { $0.id == activityId }) else { return }
        mutationEpoch += 1
        lastLocalMutationAt = Date()
        activities[idx].isArchived = isArchived
        activities[idx].archivedAt = isArchived ? ISO8601DateFormatter().string(from: Date()) : nil
        let target = activities[idx]

        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .upsertActivity, activityPayload: target))
    }

    func createCategory(name: String, icon: String = "widget") {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        let nextOrder = (categories.map(\.order).max() ?? 0) + 1
        let cat = CategoryItem(
            id: "cat_\(UUID().uuidString.prefix(8).lowercased())",
            name: trimmed,
            icon: icon,
            order: nextOrder,
            isArchived: false,
            createdAt: ISO8601DateFormatter().string(from: Date())
        )
        categories.append(cat)

        if var currentBarIds = config.sidebarCategoryIds ?? bottomBarCategoryIds {
            currentBarIds.append(cat.id)
            bottomBarCategoryIds = currentBarIds
            config.sidebarCategoryIds = currentBarIds
            UserDefaults.standard.set(currentBarIds, forKey: bottomBarIdsKey)
            enqueueStructuralMutation(PendingStructuralMutation(kind: .updateConfig, configPayload: config), flushImmediately: false)
        }

        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .upsertCategory, categoryPayload: cat))
    }

    func updateCategoryIcon(categoryId: String, icon: String) {
        guard let idx = categories.firstIndex(where: { $0.id == categoryId }) else { return }
        guard categories[idx].icon != icon else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        categories[idx].icon = icon
        let updated = categories[idx]

        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .upsertCategory, categoryPayload: updated))
    }

    func setCategoryArchived(_ categoryId: String, isArchived: Bool) {
        guard let idx = categories.firstIndex(where: { $0.id == categoryId }) else { return }
        guard categories[idx].isArchived != isArchived else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        categories[idx].isArchived = isArchived
        let target = categories[idx]

        if isArchived {
            if activeCategoryFilterId == categoryId {
                activeCategoryFilterId = nil
            }
            if var currentBarIds = config.sidebarCategoryIds ?? bottomBarCategoryIds,
               currentBarIds.contains(categoryId) {
                currentBarIds.removeAll { $0 == categoryId }
                bottomBarCategoryIds = currentBarIds
                config.sidebarCategoryIds = currentBarIds
                UserDefaults.standard.set(currentBarIds, forKey: bottomBarIdsKey)
                enqueueStructuralMutation(PendingStructuralMutation(kind: .updateConfig, configPayload: config), flushImmediately: false)
            }
        }

        saveLocalSnapshot()
        enqueueStructuralMutation(PendingStructuralMutation(kind: .upsertCategory, categoryPayload: target))
    }

    func permanentlyDeleteActivity(_ activityId: String) {
        let beforeCount = activities.count
        activities.removeAll { $0.id == activityId }
        guard activities.count != beforeCount else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()

        let nowIso = ISO8601DateFormatter().string(from: Date())
        var modifiedLogs: [MonthlyActivityLog] = []
        for (ym, var log) in monthlyLogs {
            var changed = false
            for (dayKey, var ids) in log.days {
                let prev = ids.count
                ids.removeAll { $0 == activityId }
                if ids.count != prev {
                    log.days[dayKey] = ids
                    changed = true
                }
            }
            if changed {
                log.updatedAt = nowIso
                monthlyLogs[ym] = log
                modifiedLogs.append(log)
            }
        }

        saveLocalSnapshot()
        enqueueStructuralMutation(
            PendingStructuralMutation(kind: .deleteActivity, targetId: activityId),
            flushImmediately: modifiedLogs.isEmpty
        )
        for (i, log) in modifiedLogs.enumerated() {
            enqueueStructuralMutation(
                PendingStructuralMutation(kind: .replaceMonthLog, monthLogPayload: log),
                flushImmediately: i == modifiedLogs.count - 1
            )
        }
    }

    func permanentlyDeleteCategory(_ categoryId: String) {
        let childIds = Set(activities.filter { $0.categoryId == categoryId }.map(\.id))
        let catExists = categories.contains { $0.id == categoryId }
        guard catExists || !childIds.isEmpty else { return }

        mutationEpoch += 1
        lastLocalMutationAt = Date()

        categories.removeAll { $0.id == categoryId }
        activities.removeAll { $0.categoryId == categoryId }

        if activeCategoryFilterId == categoryId {
            activeCategoryFilterId = nil
        }

        var sidebarChanged = false
        if var currentBarIds = config.sidebarCategoryIds ?? bottomBarCategoryIds,
           currentBarIds.contains(categoryId) {
            currentBarIds.removeAll { $0 == categoryId }
            bottomBarCategoryIds = currentBarIds
            config.sidebarCategoryIds = currentBarIds
            UserDefaults.standard.set(currentBarIds, forKey: bottomBarIdsKey)
            sidebarChanged = true
        }

        let nowIso = ISO8601DateFormatter().string(from: Date())
        var modifiedLogs: [MonthlyActivityLog] = []
        if !childIds.isEmpty {
            for (ym, var log) in monthlyLogs {
                var changed = false
                for (dayKey, var ids) in log.days {
                    let prev = ids.count
                    ids.removeAll { childIds.contains($0) }
                    if ids.count != prev {
                        log.days[dayKey] = ids
                        changed = true
                    }
                }
                if changed {
                    log.updatedAt = nowIso
                    monthlyLogs[ym] = log
                    modifiedLogs.append(log)
                }
            }
        }

        saveLocalSnapshot()
        if sidebarChanged {
            enqueueStructuralMutation(
                PendingStructuralMutation(kind: .updateConfig, configPayload: config),
                flushImmediately: false
            )
        }

        let childArray = Array(childIds)
        enqueueStructuralMutation(
            PendingStructuralMutation(kind: .deleteCategory, targetId: categoryId),
            flushImmediately: childArray.isEmpty && modifiedLogs.isEmpty
        )
        for (i, childId) in childArray.enumerated() {
            let flush = (i == childArray.count - 1) && modifiedLogs.isEmpty
            enqueueStructuralMutation(
                PendingStructuralMutation(kind: .deleteActivity, targetId: childId),
                flushImmediately: flush
            )
        }
        for (i, log) in modifiedLogs.enumerated() {
            enqueueStructuralMutation(
                PendingStructuralMutation(kind: .replaceMonthLog, monthLogPayload: log),
                flushImmediately: i == modifiedLogs.count - 1
            )
        }
    }

    func moveCategory(fromId: String, toId: String) {
        guard fromId != toId else { return }
        var ordered = activeCategories
        guard let fromIdx = ordered.firstIndex(where: { $0.id == fromId }),
              let toIdx = ordered.firstIndex(where: { $0.id == toId }) else {
            return
        }

        mutationEpoch += 1
        lastLocalMutationAt = Date()
        hasPendingCategoryOrderChange = true

        let moved = ordered.remove(at: fromIdx)
        ordered.insert(moved, at: toIdx)

        for (i, cat) in ordered.enumerated() {
            if let masterIdx = categories.firstIndex(where: { $0.id == cat.id }) {
                categories[masterIdx].order = i + 1
            }
        }
    }

    func finishCategoryDrag(expectedSourceId: String? = nil) {
        if let expectedSourceId, draggingCategoryId != expectedSourceId {
            return
        }
        withAnimation(.snappy(duration: 0.16)) {
            draggingCategoryId = nil
        }
        if hasPendingCategoryOrderChange {
            hasPendingCategoryOrderChange = false
            persistCategoryOrder()
        }
    }

    func persistCategoryOrder() {
        mutationEpoch += 1
        lastLocalMutationAt = Date()
        saveLocalSnapshot()
        let snapshotCats = activeCategories
        for (i, cat) in snapshotCats.enumerated() {
            let flush = (i == snapshotCats.count - 1)
            enqueueStructuralMutation(
                PendingStructuralMutation(kind: .upsertCategory, categoryPayload: cat),
                flushImmediately: flush
            )
        }
    }

    private func enqueueStructuralMutation(_ item: PendingStructuralMutation, flushImmediately: Bool = true) {
        pendingStructural.removeAll { existing in
            existing.kind == item.kind &&
            ((item.kind == .upsertCategory && existing.categoryPayload?.id == item.categoryPayload?.id) ||
             (item.kind == .upsertActivity && existing.activityPayload?.id == item.activityPayload?.id) ||
             (item.kind == .deleteCategory && existing.targetId == item.targetId) ||
             (item.kind == .deleteActivity && existing.targetId == item.targetId) ||
             (item.kind == .replaceMonthLog && existing.monthLogPayload?.yearMonth == item.monthLogPayload?.yearMonth) ||
             item.kind == .updateConfig)
        }
        pendingStructural.append(item)
        saveOfflineMutationsToDisk()

        if flushImmediately {
            Task { @MainActor in
                await flushStructuralMutations()
            }
        }
    }

    private func flushStructuralMutations() async {
        guard !pendingStructural.isEmpty, Date() >= writeBackoffUntil else { return }
        inFlightWrites += 1
        defer { inFlightWrites -= 1 }

        guard let token = await validIdToken(), let uid = currentUid else { return }

        let batch = pendingStructural
        let baseDocs = "projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"
        let commitURL = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents:commit")!
        let nowIso = ISO8601DateFormatter().string(from: Date())

        var writes: [[String: Any]] = []
        var hasCat = false
        var hasAct = false
        var hasCfg = false
        var hasLogs = false
        var latestCfg: UserConfig? = nil

        for m in batch {
            switch m.kind {
            case .upsertCategory:
                if let cat = m.categoryPayload {
                    writes.append(buildCategoryWrite(baseDocs: baseDocs, cat: cat, nowIso: nowIso))
                    hasCat = true
                }
            case .upsertActivity:
                if let act = m.activityPayload {
                    writes.append(buildActivityWrite(baseDocs: baseDocs, act: act, nowIso: nowIso))
                    hasAct = true
                }
            case .deleteCategory:
                if let catId = m.targetId, !catId.isEmpty {
                    writes.append(["delete": "\(baseDocs)/categories/\(catId)"])
                    hasCat = true
                }
            case .deleteActivity:
                if let actId = m.targetId, !actId.isEmpty {
                    writes.append(["delete": "\(baseDocs)/activities/\(actId)"])
                    hasAct = true
                }
            case .replaceMonthLog:
                if let log = m.monthLogPayload {
                    writes.append(buildMonthLogWrite(baseDocs: baseDocs, log: log, nowIso: nowIso))
                    hasLogs = true
                }
            case .updateConfig:
                if let cfg = m.configPayload {
                    latestCfg = cfg
                    hasCfg = true
                }
            }
        }

        guard !writes.isEmpty || hasCfg else {
            pendingStructural.removeAll()
            saveOfflineMutationsToDisk()
            return
        }

        let newCatsRev = hasCat ? generateRevisionStamp() : config.categoriesRev
        let newActsRev = hasAct ? generateRevisionStamp() : config.activitiesRev
        let newCfgRev = hasCfg ? generateRevisionStamp() : config.configRev
        let newLogsRev = hasLogs ? generateRevisionStamp() : config.logsRev

        var configFields: [String: Any] = [
            "lastModifiedBy": ["stringValue": "iOS"],
            "updatedAt": ["stringValue": nowIso]
        ]
        var configMask: [String] = ["lastModifiedBy", "updatedAt"]

        if hasCat {
            configFields["categoriesRev"] = ["stringValue": newCatsRev]
            configMask.append("categoriesRev")
        }
        if hasAct {
            configFields["activitiesRev"] = ["stringValue": newActsRev]
            configMask.append("activitiesRev")
        }
        if hasLogs {
            configFields["logsRev"] = ["stringValue": newLogsRev]
            configMask.append("logsRev")
        }
        if hasCfg, let cfg = latestCfg {
            configFields["firstUseDate"] = ["stringValue": cfg.firstUseDate]
            configFields["dayRolloverHour"] = ["integerValue": "\(cfg.dayRolloverHour)"]
            configFields["sidebarCategoryIds"] = encodeNullableStringArrayField(cfg.sidebarCategoryIds)
            configFields["configRev"] = ["stringValue": newCfgRev]
            configMask.append(contentsOf: ["firstUseDate", "dayRolloverHour", "sidebarCategoryIds", "configRev"])
        }

        writes.append([
            "update": [
                "name": "\(baseDocs)/config/main",
                "fields": configFields
            ],
            "updateMask": [
                "fieldPaths": configMask
            ]
        ])

        let start = Date()
        do {
            _ = try await sendWriteJSON(url: commitURL, method: "POST", token: token, payload: ["writes": writes])
            let ms = Int(Date().timeIntervalSince(start) * 1000)
            lastLocalMutationAt = Date()

            pendingStructural.removeFirst(min(batch.count, pendingStructural.count))
            saveOfflineMutationsToDisk()

            if hasCat { config.categoriesRev = newCatsRev; syncedCategoriesRev = newCatsRev }
            if hasAct { config.activitiesRev = newActsRev; syncedActivitiesRev = newActsRev }
            if hasCfg { config.configRev = newCfgRev; syncedConfigRev = newCfgRev }
            if hasLogs { config.logsRev = newLogsRev; syncedLogsRev = newLogsRev }
            saveLocalSnapshot()

            isOnline = true
            syncStatusText = "iOS · \(ms)ms"
        } catch {
            isOnline = false
            syncStatusText = "Offline"
        }
    }

    func uploadAttachment(activityId: String, fileName: String, data: Data, contentType: String) async throws -> AttachmentItem {
        guard let token = await validIdToken(), let uid = currentUid else {
            throw NSError(domain: "LiquidC", code: 401, userInfo: [NSLocalizedDescriptionKey: "Sin sesión."])
        }

        let objectPath = "users/\(uid)/attachments/\(activityId)/\(fileName)"
        let encodedPath = objectPath.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? objectPath
        let url = URL(string: "https://firebasestorage.googleapis.com/v0/b/\(Self.storageBucket)/o?uploadType=media&name=\(encodedPath)")!

        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(contentType, forHTTPHeaderField: "Content-Type")
        req.httpBody = data

        let (respData, resp) = try await URLSession.shared.data(for: req)
        guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode) else {
            throw NSError(domain: "LiquidC", code: 500, userInfo: [NSLocalizedDescriptionKey: "Error al subir a Storage."])
        }

        let json = (try? JSONSerialization.jsonObject(with: respData) as? [String: Any]) ?? [:]
        let dlToken = json["downloadTokens"] as? String ?? ""
        let dlURL = dlToken.isEmpty
            ? "https://firebasestorage.googleapis.com/v0/b/\(Self.storageBucket)/o/\(encodedPath)?alt=media"
            : "https://firebasestorage.googleapis.com/v0/b/\(Self.storageBucket)/o/\(encodedPath)?alt=media&token=\(dlToken)"

        let type = fileName.lowercased().hasSuffix(".pdf") ? "pdf" : "image"
        return AttachmentItem(name: fileName, url: dlURL, type: type)
    }

    // MARK: - Delta Watchdog (1 lectura config/main -> descarga selectiva)
    private func checkRemoteDelta() async {
        guard Date() >= readBackoffUntil else { return }
        guard pendingToggles.isEmpty && inFlightWrites == 0 else { return }
        guard Date().timeIntervalSince(lastLocalMutationAt) >= 2.5 else { return }

        let epochAtStart = mutationEpoch
        lastDeltaCheckAt = Date()
        let start = Date()

        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let baseURL = "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"
        let (cfgDoc, cfgNotFound, cfgOk) = await getSingleDocument(url: URL(string: "\(baseURL)/config/main")!, token: token)

        guard mutationEpoch == epochAtStart && pendingToggles.isEmpty else { return }
        guard cfgOk else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        if cfgNotFound {
            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
            return
        }

        guard let cfgDoc else { return }
        let (remoteCfg, lastOrigin) = parseUserConfig(cfgDoc)

        let pendingCat = pendingStructural.contains { $0.kind == .upsertCategory || $0.kind == .deleteCategory }
        let pendingAct = pendingStructural.contains { $0.kind == .upsertActivity || $0.kind == .deleteActivity }
        let pendingCfg = pendingStructural.contains { $0.kind == .updateConfig }

        let legacyMetaDue = Date().timeIntervalSince(lastLegacyMetaPullAt) >= 600
        let needCats = !pendingCat &&
            ((!remoteCfg.categoriesRev.isEmpty && remoteCfg.categoriesRev != syncedCategoriesRev) ||
             (remoteCfg.categoriesRev.isEmpty && legacyMetaDue))

        let needActs = !pendingAct &&
            ((!remoteCfg.activitiesRev.isEmpty && remoteCfg.activitiesRev != syncedActivitiesRev) ||
             (remoteCfg.activitiesRev.isEmpty && legacyMetaDue))

        let needLogs = pendingToggles.isEmpty &&
            ((!remoteCfg.logsRev.isEmpty && remoteCfg.logsRev != syncedLogsRev) ||
             (remoteCfg.logsRev.isEmpty && Date().timeIntervalSince(lastLegacyLogPullAt) >= 60))

        if remoteCfg.categoriesRev.isEmpty && remoteCfg.activitiesRev.isEmpty && legacyMetaDue {
            lastLegacyMetaPullAt = Date()
        }
        if remoteCfg.logsRev.isEmpty && needLogs {
            lastLegacyLogPullAt = Date()
        }

        let needCfg = !pendingCfg &&
            ((!remoteCfg.configRev.isEmpty && remoteCfg.configRev != syncedConfigRev) ||
             remoteCfg.firstUseDate != config.firstUseDate ||
             remoteCfg.dayRolloverHour != config.dayRolloverHour ||
             remoteCfg.sidebarCategoryIds != config.sidebarCategoryIds)

        var changed = false

        if needCfg {
            config.firstUseDate = remoteCfg.firstUseDate
            config.dayRolloverHour = remoteCfg.dayRolloverHour
            config.sidebarCategoryIds = remoteCfg.sidebarCategoryIds
            config.configRev = remoteCfg.configRev
            config.updatedAt = remoteCfg.updatedAt
            syncedConfigRev = remoteCfg.configRev
            applyRemoteSidebarToDefaults(remoteCfg.sidebarCategoryIds)
            changed = true
        }

        if needCats,
           let catsJSON = try? await getJSON(url: URL(string: "\(baseURL)/categories?pageSize=100")!, token: token),
           let docs = catsJSON["documents"] as? [[String: Any]], !docs.isEmpty,
           mutationEpoch == epochAtStart {
            let parsed = parseCategories(docs)
            if !parsed.isEmpty {
                self.categories = parsed.sorted { $0.order < $1.order }
                config.categoriesRev = remoteCfg.categoriesRev
                syncedCategoriesRev = remoteCfg.categoriesRev
                changed = true
            }
        }

        if needActs,
           let actsJSON = try? await getJSON(url: URL(string: "\(baseURL)/activities?pageSize=200")!, token: token),
           let docs = actsJSON["documents"] as? [[String: Any]], !docs.isEmpty,
           mutationEpoch == epochAtStart {
            let parsed = parseActivities(docs)
            if !parsed.isEmpty {
                self.activities = parsed.sorted { $0.order < $1.order }
                config.activitiesRev = remoteCfg.activitiesRev
                syncedActivitiesRev = remoteCfg.activitiesRev
                changed = true
            }
        }

        if needLogs {
            if await pullActiveMonthsLogs(baseURL: baseURL, token: token, epochAtStart: epochAtStart) {
                config.logsRev = remoteCfg.logsRev
                syncedLogsRev = remoteCfg.logsRev
                changed = true
            }
        }

        guard mutationEpoch == epochAtStart else { return }

        if changed {
            saveLocalSnapshot()
        }

        let ms = Int(Date().timeIntervalSince(start) * 1000)
        isOnline = true
        syncStatusText = "\(lastOrigin.isEmpty ? "iOS" : lastOrigin) · \(ms)ms"
    }

    private func pullActiveMonthsLogs(baseURL: String, token: String, epochAtStart: Int) async -> Bool {
        let today = LogicalDateService.logicalToday(rolloverHour: config.dayRolloverHour)
        let cal = Calendar.current
        var refDates: [Date] = [today]
        if cal.component(.day, from: today) <= 2,
           let prevMonth = cal.date(byAdding: .month, value: -1, to: today) {
            refDates.append(prevMonth)
        }

        var fetchedAny = false
        for refDate in refDates {
            let ym = LogicalDateService.yearMonthKey(from: refDate)
            let docId = LogicalDateService.documentId(from: refDate)
            let (doc, notFound, ok) = await getSingleDocument(url: URL(string: "\(baseURL)/activity_logs/\(docId)")!, token: token)

            guard mutationEpoch == epochAtStart && pendingToggles.isEmpty else { return false }
            guard ok else { return fetchedAny }

            if notFound {
                monthlyLogs.removeValue(forKey: ym)
                fetchedAny = true
            } else if let doc {
                let (parsedMap, _) = parseMonthlyLogs([doc])
                if let monthLog = parsedMap[ym] ?? parsedMap.values.first {
                    monthlyLogs[ym] = monthLog
                    fetchedAny = true
                }
            }
        }
        return fetchedAny
    }

    private func pullRemoteChanges(seedIfEmpty: Bool, ignoreCooldown: Bool) async {
        if !ignoreCooldown {
            if Date() < readBackoffUntil { return }
            if !pendingToggles.isEmpty || inFlightWrites > 0 { return }
            if Date().timeIntervalSince(lastLocalMutationAt) < 2.5 { return }
        }

        let epochAtStart = mutationEpoch
        let start = Date()
        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let baseURL = "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"
        let pendingCat = pendingStructural.contains { $0.kind == .upsertCategory || $0.kind == .deleteCategory }
        let pendingAct = pendingStructural.contains { $0.kind == .upsertActivity || $0.kind == .deleteActivity }
        let pendingCfg = pendingStructural.contains { $0.kind == .updateConfig }

        var latestOrigin = "iOS"
        let (cfgDoc, cfgNotFound, _) = await getSingleDocument(url: URL(string: "\(baseURL)/config/main")!, token: token)
        if let cfgDoc {
            let (remoteCfg, origin) = parseUserConfig(cfgDoc)
            if !origin.isEmpty { latestOrigin = origin }
            if !pendingCfg && mutationEpoch == epochAtStart {
                config.firstUseDate = remoteCfg.firstUseDate
                config.dayRolloverHour = remoteCfg.dayRolloverHour
                config.sidebarCategoryIds = remoteCfg.sidebarCategoryIds
                config.configRev = remoteCfg.configRev
                syncedConfigRev = remoteCfg.configRev
                applyRemoteSidebarToDefaults(remoteCfg.sidebarCategoryIds)
            }
            config.logsRev = remoteCfg.logsRev
            config.categoriesRev = remoteCfg.categoriesRev
            config.activitiesRev = remoteCfg.activitiesRev
            if !pendingCat { syncedCategoriesRev = remoteCfg.categoriesRev }
            if !pendingAct { syncedActivitiesRev = remoteCfg.activitiesRev }
            if pendingToggles.isEmpty { syncedLogsRev = remoteCfg.logsRev }
        }

        if let catsJSON = try? await getJSON(url: URL(string: "\(baseURL)/categories?pageSize=100")!, token: token) {
            if let docs = catsJSON["documents"] as? [[String: Any]], !docs.isEmpty {
                let parsed = parseCategories(docs)
                if !parsed.isEmpty, mutationEpoch == epochAtStart, !pendingCat {
                    self.categories = parsed.sorted { $0.order < $1.order }
                }
            } else if seedIfEmpty || cfgNotFound {
                await seedInitialData(uid: uid, token: token)
            }
        }

        if let actsJSON = try? await getJSON(url: URL(string: "\(baseURL)/activities?pageSize=200")!, token: token),
           let docs = actsJSON["documents"] as? [[String: Any]], !docs.isEmpty {
            let parsed = parseActivities(docs)
            if !parsed.isEmpty, mutationEpoch == epochAtStart, !pendingAct {
                self.activities = parsed.sorted { $0.order < $1.order }
            }
        }

        guard let logsJSON = try? await getJSON(url: URL(string: "\(baseURL)/activity_logs?pageSize=24")!, token: token) else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        guard mutationEpoch == epochAtStart && pendingToggles.isEmpty else {
            return
        }

        if let docs = logsJSON["documents"] as? [[String: Any]] {
            var (parsedLogs, origin) = parseMonthlyLogs(docs)
            for pending in pendingToggles.values {
                var mLog = parsedLogs[pending.yearMonth] ?? MonthlyActivityLog(yearMonth: pending.yearMonth, days: [:], updatedAt: "")
                var arr = mLog.days[pending.dayKey] ?? []
                if pending.isCompleted && !arr.contains(pending.activityId) {
                    arr.append(pending.activityId)
                } else if !pending.isCompleted {
                    arr.removeAll { $0 == pending.activityId }
                }
                mLog.days[pending.dayKey] = arr
                parsedLogs[pending.yearMonth] = mLog
            }
            self.monthlyLogs = parsedLogs
            if !origin.isEmpty { latestOrigin = origin }
        } else {
            self.monthlyLogs = [:]
        }

        saveLocalSnapshot()
        lastLegacyMetaPullAt = Date()
        lastLegacyLogPullAt = Date()
        lastDeltaCheckAt = Date()
        let ms = Int(Date().timeIntervalSince(start) * 1000)
        self.isOnline = true
        self.syncStatusText = "\(latestOrigin) · \(ms)ms"
    }

    private func seedInitialData(uid: String, token: String) async {
        let baseDocs = "projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"
        let commitURL = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents:commit")!
        let nowIso = ISO8601DateFormatter().string(from: Date())

        var writes: [[String: Any]] = [[
            "update": [
                "name": "\(baseDocs)/config/main",
                "fields": [
                    "firstUseDate": ["stringValue": config.firstUseDate],
                    "dayRolloverHour": ["integerValue": "\(config.dayRolloverHour)"],
                    "sidebarCategoryIds": encodeNullableStringArrayField(config.sidebarCategoryIds),
                    "logsRev": ["stringValue": config.logsRev],
                    "categoriesRev": ["stringValue": config.categoriesRev],
                    "activitiesRev": ["stringValue": config.activitiesRev],
                    "configRev": ["stringValue": config.configRev],
                    "lastModifiedBy": ["stringValue": "iOS"],
                    "updatedAt": ["stringValue": nowIso]
                ]
            ]
        ]]
        for cat in categories {
            writes.append(buildCategoryWrite(baseDocs: baseDocs, cat: cat, nowIso: nowIso))
        }
        for act in activities {
            writes.append(buildActivityWrite(baseDocs: baseDocs, act: act, nowIso: nowIso))
        }
        _ = try? await sendWriteJSON(url: commitURL, method: "POST", token: token, payload: ["writes": writes])
    }

    private func buildMonthLogWrite(baseDocs: String, log: MonthlyActivityLog, nowIso: String) -> [String: Any] {
        let docId = "logs_\(log.yearMonth.replacingOccurrences(of: "-", with: "_"))"
        var dayFields: [String: Any] = [:]
        for (dayKey, ids) in log.days {
            dayFields[dayKey] = [
                "arrayValue": [
                    "values": ids.map { ["stringValue": $0] }
                ]
            ]
        }
        return [
            "update": [
                "name": "\(baseDocs)/activity_logs/\(docId)",
                "fields": [
                    "yearMonth": ["stringValue": log.yearMonth],
                    "days": ["mapValue": ["fields": dayFields]],
                    "lastModifiedBy": ["stringValue": "iOS"],
                    "updatedAt": ["stringValue": nowIso]
                ]
            ]
        ]
    }

    private func buildCategoryWrite(baseDocs: String, cat: CategoryItem, nowIso: String) -> [String: Any] {
        [
            "update": [
                "name": "\(baseDocs)/categories/\(cat.id)",
                "fields": [
                    "id": ["stringValue": cat.id],
                    "name": ["stringValue": cat.name],
                    "icon": ["stringValue": cat.icon],
                    "order": ["integerValue": "\(cat.order)"],
                    "isArchived": ["booleanValue": cat.isArchived],
                    "createdAt": ["stringValue": cat.createdAt],
                    "lastModifiedBy": ["stringValue": "iOS"],
                    "updatedAt": ["stringValue": nowIso]
                ]
            ]
        ]
    }

    private func buildActivityWrite(baseDocs: String, act: ActivityItem, nowIso: String) -> [String: Any] {
        let attValues: [[String: Any]] = act.attachments.map { a in
            [
                "mapValue": [
                    "fields": [
                        "name": ["stringValue": a.name],
                        "url": ["stringValue": a.url],
                        "type": ["stringValue": a.type]
                    ]
                ]
            ]
        }

        var fields: [String: Any] = [
            "id": ["stringValue": act.id],
            "categoryId": ["stringValue": act.categoryId],
            "name": ["stringValue": act.name],
            "order": ["integerValue": "\(act.order)"],
            "hasDetail": ["booleanValue": act.hasDetail],
            "markdownContent": ["stringValue": act.markdownContent],
            "attachments": ["arrayValue": ["values": attValues]],
            "isArchived": ["booleanValue": act.isArchived],
            "createdAt": ["stringValue": act.createdAt],
            "lastModifiedBy": ["stringValue": "iOS"],
            "updatedAt": ["stringValue": nowIso]
        ]
        if let archivedAt = act.archivedAt, !archivedAt.isEmpty {
            fields["archivedAt"] = ["stringValue": archivedAt]
        }

        return [
            "update": [
                "name": "\(baseDocs)/activities/\(act.id)",
                "fields": fields
            ]
        ]
    }

    private func encodeNullableStringArrayField(_ ids: [String]?) -> [String: Any] {
        if let ids {
            return [
                "arrayValue": [
                    "values": ids.map { ["stringValue": $0] }
                ]
            ]
        }
        return ["nullValue": NSNull()]
    }

    private func applyRemoteSidebarToDefaults(_ ids: [String]?) {
        bottomBarCategoryIds = ids
        if let ids {
            UserDefaults.standard.set(ids, forKey: bottomBarIdsKey)
        } else {
            UserDefaults.standard.removeObject(forKey: bottomBarIdsKey)
        }
    }

    private func parseUserConfig(_ doc: [String: Any]) -> (UserConfig, String) {
        guard let f = doc["fields"] as? [String: Any] else {
            return (config, "iOS")
        }
        let origin = stringField(f, "lastModifiedBy", fallback: "iOS")

        var sidebarIds: [String]? = nil
        if let sideProp = f["sidebarCategoryIds"] as? [String: Any],
           let arrVal = sideProp["arrayValue"] as? [String: Any] {
            if let vals = arrVal["values"] as? [[String: Any]] {
                sidebarIds = vals.compactMap { $0["stringValue"] as? String }.filter { !$0.isEmpty }
            } else {
                sidebarIds = []
            }
        }

        let cfg = UserConfig(
            firstUseDate: stringField(f, "firstUseDate", fallback: config.firstUseDate),
            dayRolloverHour: intField(f, "dayRolloverHour", fallback: 4),
            sidebarCategoryIds: sidebarIds,
            logsRev: stringField(f, "logsRev", fallback: ""),
            categoriesRev: stringField(f, "categoriesRev", fallback: ""),
            activitiesRev: stringField(f, "activitiesRev", fallback: ""),
            configRev: stringField(f, "configRev", fallback: ""),
            updatedAt: stringField(f, "updatedAt", fallback: ISO8601DateFormatter().string(from: Date()))
        )
        return (cfg, origin)
    }

    private func parseCategories(_ docs: [[String: Any]]) -> [CategoryItem] {
        docs.compactMap { doc in
            guard let f = doc["fields"] as? [String: Any] else { return nil }
            let docId = extractDocId(doc)
            return CategoryItem(
                id: stringField(f, "id", fallback: docId),
                name: stringField(f, "name", fallback: ""),
                icon: stringField(f, "icon", fallback: ""),
                order: intField(f, "order", fallback: 1),
                isArchived: boolField(f, "isArchived", fallback: false),
                createdAt: stringField(f, "createdAt", fallback: "")
            )
        }
    }

    private func parseActivities(_ docs: [[String: Any]]) -> [ActivityItem] {
        docs.compactMap { doc in
            guard let f = doc["fields"] as? [String: Any] else { return nil }
            let docId = extractDocId(doc)
            var attachments: [AttachmentItem] = []
            if let attProp = f["attachments"] as? [String: Any],
               let arrVal = attProp["arrayValue"] as? [String: Any],
               let vals = arrVal["values"] as? [[String: Any]] {
                for v in vals {
                    if let mv = v["mapValue"] as? [String: Any],
                       let af = mv["fields"] as? [String: Any] {
                        attachments.append(
                            AttachmentItem(
                                name: stringField(af, "name", fallback: ""),
                                url: stringField(af, "url", fallback: ""),
                                type: stringField(af, "type", fallback: "pdf")
                            )
                        )
                    }
                }
            }

            return ActivityItem(
                id: stringField(f, "id", fallback: docId),
                categoryId: stringField(f, "categoryId", fallback: ""),
                name: stringField(f, "name", fallback: ""),
                order: intField(f, "order", fallback: 1),
                hasDetail: boolField(f, "hasDetail", fallback: false),
                markdownContent: stringField(f, "markdownContent", fallback: ""),
                attachments: attachments,
                isArchived: boolField(f, "isArchived", fallback: false),
                createdAt: stringField(f, "createdAt", fallback: ""),
                archivedAt: f["archivedAt"] != nil ? stringField(f, "archivedAt", fallback: "") : nil
            )
        }
    }

    private func parseMonthlyLogs(_ docs: [[String: Any]]) -> ([String: MonthlyActivityLog], String) {
        var result: [String: MonthlyActivityLog] = [:]
        var latestOrigin = "iOS"
        var latestTime = ""

        for doc in docs {
            guard let f = doc["fields"] as? [String: Any] else { continue }
            let docId = extractDocId(doc)
            let ym = stringField(f, "yearMonth", fallback: docId.replacingOccurrences(of: "logs_", with: "").replacingOccurrences(of: "_", with: "-"))
            let updatedAt = stringField(f, "updatedAt", fallback: "")
            let origin = stringField(f, "lastModifiedBy", fallback: "iOS")

            if updatedAt >= latestTime, !origin.isEmpty {
                latestTime = updatedAt
                latestOrigin = origin
            }

            var daysMap: [String: [String]] = [:]
            if let daysProp = f["days"] as? [String: Any],
               let mapVal = daysProp["mapValue"] as? [String: Any],
               let dayFields = mapVal["fields"] as? [String: Any] {
                for (dayKey, rawVal) in dayFields {
                    guard let dayDict = rawVal as? [String: Any],
                          let arrVal = dayDict["arrayValue"] as? [String: Any],
                          let vals = arrVal["values"] as? [[String: Any]] else {
                        daysMap[dayKey] = []
                        continue
                    }
                    let ids = vals.compactMap { $0["stringValue"] as? String }.filter { !$0.isEmpty }
                    daysMap[dayKey] = Array(Set(ids))
                }
            }

            result[ym] = MonthlyActivityLog(yearMonth: ym, days: daysMap, updatedAt: updatedAt)
        }

        return (result, latestOrigin)
    }

    private func generateRevisionStamp() -> String {
        "\(Int(Date().timeIntervalSince1970 * 1000))_\(UUID().uuidString.prefix(6).lowercased())"
    }

    private func extractDocId(_ doc: [String: Any]) -> String {
        guard let full = doc["name"] as? String else { return "" }
        return full.components(separatedBy: "/").last ?? full
    }

    private func stringField(_ fields: [String: Any], _ key: String, fallback: String) -> String {
        ((fields[key] as? [String: Any])?["stringValue"] as? String) ?? fallback
    }

    private func intField(_ fields: [String: Any], _ key: String, fallback: Int) -> Int {
        if let str = (fields[key] as? [String: Any])?["integerValue"] as? String, let val = Int(str) {
            return val
        }
        return fallback
    }

    private func boolField(_ fields: [String: Any], _ key: String, fallback: Bool) -> Bool {
        ((fields[key] as? [String: Any])?["booleanValue"] as? Bool) ?? fallback
    }

    private func validIdToken() async -> String? {
        if let token = currentIdToken, Date() < tokenExpiresAt {
            return token
        }
        guard let refreshToken = UserDefaults.standard.string(forKey: refreshTokenKey), !refreshToken.isEmpty else {
            return nil
        }
        let ok = await refreshIdToken(using: refreshToken)
        return ok ? currentIdToken : nil
    }

    private func refreshIdToken(using refreshToken: String) async -> Bool {
        guard let url = URL(string: "https://securetoken.googleapis.com/v1/token?key=\(Self.apiKey)") else { return false }
        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        let body = "grant_type=refresh_token&refresh_token=\(refreshToken)"
        req.httpBody = body.data(using: .utf8)

        guard let (data, resp) = try? await URLSession.shared.data(for: req),
              let http = resp as? HTTPURLResponse, http.statusCode == 200,
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let idToken = json["id_token"] as? String,
              let uid = json["user_id"] as? String else {
            return false
        }

        self.currentIdToken = idToken
        self.currentUid = uid
        self.tokenExpiresAt = Date().addingTimeInterval(3300)
        if let newRefresh = json["refresh_token"] as? String, !newRefresh.isEmpty {
            UserDefaults.standard.set(newRefresh, forKey: refreshTokenKey)
        }
        return true
    }

    private func getSingleDocument(url: URL, token: String) async -> (doc: [String: Any]?, notFound: Bool, ok: Bool) {
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        guard let (data, resp) = try? await URLSession.shared.data(for: req),
              let http = resp as? HTTPURLResponse else {
            return (nil, false, false)
        }
        if http.statusCode == 404 {
            return (nil, true, true)
        }
        if http.statusCode == 429 {
            readBackoffUntil = Date().addingTimeInterval(300)
            return (nil, false, false)
        }
        guard (200..<300).contains(http.statusCode),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return (nil, false, false)
        }
        return (json, false, true)
    }

    private func getJSON(url: URL, token: String) async throws -> [String: Any] {
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        let (data, resp) = try await URLSession.shared.data(for: req)
        if let http = resp as? HTTPURLResponse, http.statusCode == 429 {
            readBackoffUntil = Date().addingTimeInterval(300)
            throw URLError(.badServerResponse)
        }
        guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode),
              let json = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw URLError(.badServerResponse)
        }
        return json
    }

    private func sendWriteJSON(url: URL, method: String, token: String, payload: [String: Any]) async throws -> [String: Any] {
        var req = URLRequest(url: url)
        req.httpMethod = method
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try JSONSerialization.data(withJSONObject: payload)
        let (data, resp) = try await URLSession.shared.data(for: req)
        if let http = resp as? HTTPURLResponse, http.statusCode == 429 {
            writeBackoffUntil = Date().addingTimeInterval(300)
            throw URLError(.badServerResponse)
        }
        guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode) else {
            throw URLError(.badServerResponse)
        }
        return (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
    }

    private func startWatchdogLoop() {
        pollTask?.cancel()
        pollTask = Task { @MainActor in
            var tick = 0
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 8_000_000_000)
                if Task.isCancelled { break }
                tick += 1

                if Date() >= writeBackoffUntil {
                    if !pendingToggles.isEmpty && Date().timeIntervalSince(lastLocalMutationAt) >= 0.35 {
                        await flushCoalescedToggles()
                    }
                    if !pendingStructural.isEmpty {
                        await flushStructuralMutations()
                    }
                }

                if Date() < readBackoffUntil { continue }

                if tick % 75 == 0 {
                    await pullRemoteChanges(seedIfEmpty: false, ignoreCooldown: false)
                } else {
                    await checkRemoteDelta()
                }
            }
        }
    }

    private func loadPendingTogglesFromDisk() {
        guard FileManager.default.fileExists(atPath: pendingTogglesURL.path),
              let data = try? Data(contentsOf: pendingTogglesURL),
              let decoded = try? JSONDecoder().decode([PendingToggleEntry].self, from: data),
              !decoded.isEmpty else {
            return
        }
        var maxEpoch = mutationEpoch
        for entry in decoded {
            let key = "\(entry.yearMonth):\(entry.dayKey):\(entry.activityId)"
            pendingToggles[key] = entry
            if entry.epoch > maxEpoch { maxEpoch = entry.epoch }
        }
        mutationEpoch = maxEpoch
    }

    private func savePendingTogglesToDisk() {
        let entries = Array(pendingToggles.values)
        if let data = try? JSONEncoder().encode(entries) {
            try? data.write(to: pendingTogglesURL, options: .atomic)
        }
    }

    private func loadOfflineMutationsFromDisk() {
        guard FileManager.default.fileExists(atPath: offlineMutationsURL.path),
              let data = try? Data(contentsOf: offlineMutationsURL),
              let decoded = try? JSONDecoder().decode([PendingStructuralMutation].self, from: data) else {
            return
        }
        pendingStructural = decoded
    }

    private func saveOfflineMutationsToDisk() {
        if let data = try? JSONEncoder().encode(pendingStructural) {
            try? data.write(to: offlineMutationsURL, options: .atomic)
        }
    }

    private struct LocalSnapshotEnvelope: Codable {
        var config: UserConfig
        var categories: [CategoryItem]
        var activities: [ActivityItem]
        var monthlyLogs: [String: MonthlyActivityLog]
        var syncedLogsRev: String?
        var syncedCategoriesRev: String?
        var syncedActivitiesRev: String?
        var syncedConfigRev: String?
    }

    private func loadLocalSnapshot() {
        guard FileManager.default.fileExists(atPath: localCacheURL.path),
              let data = try? Data(contentsOf: localCacheURL),
              let decoded = try? JSONDecoder().decode(LocalSnapshotEnvelope.self, from: data) else {
            return
        }
        self.config = decoded.config
        self.categories = decoded.categories
        self.activities = decoded.activities
        self.monthlyLogs = decoded.monthlyLogs
        self.syncedLogsRev = decoded.syncedLogsRev ?? ""
        self.syncedCategoriesRev = decoded.syncedCategoriesRev ?? ""
        self.syncedActivitiesRev = decoded.syncedActivitiesRev ?? ""
        self.syncedConfigRev = decoded.syncedConfigRev ?? ""
    }

    private func saveLocalSnapshot() {
        let envelope = LocalSnapshotEnvelope(
            config: config,
            categories: categories,
            activities: activities,
            monthlyLogs: monthlyLogs,
            syncedLogsRev: syncedLogsRev,
            syncedCategoriesRev: syncedCategoriesRev,
            syncedActivitiesRev: syncedActivitiesRev,
            syncedConfigRev: syncedConfigRev
        )
        if let data = try? JSONEncoder().encode(envelope) {
            try? data.write(to: localCacheURL, options: .atomic)
        }
    }
}
