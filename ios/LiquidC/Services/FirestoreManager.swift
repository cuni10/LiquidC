import Foundation
import SwiftUI

/// Motor de sincronización Cloud Firestore para iOS 26 con Algoritmo de Coalescencia de Mutaciones
/// y Barrera de Época (Lamport/Mutation Epoch Guard + Write Debouncing de 350 ms) para evitar
/// que las casillas se reviertan al tocar rápidamente.
@MainActor
final class FirestoreManager: ObservableObject {
    static let sessionVersionKey = "liquidc.session.version.v2"
    static let currentSessionVersion = "v2_manual_auth"
    static let projectId = "liquidc-cuni"
    static let apiKey = "AIzaSyDOK-AFdV2ao-YAN7IpCwNVAFrCEHfkPu0"
    static let storageBucket = "liquidc-cuni.firebasestorage.app"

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

    private var pendingToggles: [String: PendingToggleEntry] = [:]
    private var mutationEpoch: Int = 0
    private var inFlightWrites: Int = 0
    private var lastLocalMutationAt: Date = .distantPast
    private var lastFullPullAt: Date = .distantPast
    private var quotaBackoffUntil: Date = .distantPast
    private var debounceTask: Task<Void, Never>?

    private var currentIdToken: String?
    private var currentUid: String?
    private var tokenExpiresAt: Date = .distantPast
    private var pollTask: Task<Void, Never>?
    private let localCacheURL: URL
    private let pendingTogglesURL: URL

    private let refreshTokenKey = "liquidc.auth.refreshToken.v2"
    private let uidKey = "liquidc.auth.uid.v2"
    private let emailKey = "liquidc.auth.email.v2"
    private let bottomBarIdsKey = "liquidc.ui.bottomBarCategoryIds.v1"

    init() {
        let docs = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        self.localCacheURL = docs.appendingPathComponent("liquidc_local_snapshot_v2.json")
        self.pendingTogglesURL = docs.appendingPathComponent("liquidc_pending_toggles_v2.json")

        let today = LogicalDateService.logicalToday()
        self.selectedDate = today
        self.config = UserConfig(
            firstUseDate: LogicalDateService.isoDateString(from: today),
            dayRolloverHour: LogicalDateService.defaultRolloverHour,
            updatedAt: ISO8601DateFormatter().string(from: Date())
        )
        self.categories = InitialSeedData.defaultCategories
        self.activities = InitialSeedData.defaultActivities
        self.monthlyLogs = [:]
        self.bottomBarCategoryIds = UserDefaults.standard.stringArray(forKey: bottomBarIdsKey)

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

    var visibleDashboardCategories: [CategoryItem] {
        let all = activeCategories
        if let filterId = activeCategoryFilterId {
            return all.filter { $0.id == filterId }
        }
        return all
    }

    var bottomBarCategories: [CategoryItem] {
        let all = activeCategories
        guard let configured = bottomBarCategoryIds else {
            return all
        }
        let allowed = Set(configured)
        return all.filter { allowed.contains($0.id) }
    }

    func isCategoryInBottomBar(_ categoryId: String) -> Bool {
        guard let configured = bottomBarCategoryIds else {
            return true
        }
        return configured.contains(categoryId)
    }

    func toggleBottomBarCategory(_ categoryId: String) {
        var current = bottomBarCategoryIds ?? activeCategories.map(\.id)
        if let idx = current.firstIndex(of: categoryId) {
            current.remove(at: idx)
        } else {
            current.append(categoryId)
        }
        bottomBarCategoryIds = current
        UserDefaults.standard.set(current, forKey: bottomBarIdsKey)
    }

    var archivedActivities: [ActivityItem] {
        activities.filter { $0.isArchived }.sorted { $0.name < $1.name }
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
        let ok = await refreshIdToken(using: savedRefresh)
        if ok {
            isLoggedIn = true
            await flushCoalescedToggles()
            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
            startPollingLoop()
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
            self.isLoggedIn = true

            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
            startPollingLoop()
        } catch {
            loginErrorText = error.localizedDescription
        }
    }

    func logoutAndReset() {
        debounceTask?.cancel()
        pollTask?.cancel()
        pollTask = nil
        pendingToggles.removeAll()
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
        pendingToggles.removeAll()
        quotaBackoffUntil = .distantPast
        let today = LogicalDateService.logicalToday()
        self.selectedDate = today
        self.config = UserConfig(
            firstUseDate: LogicalDateService.isoDateString(from: today),
            dayRolloverHour: LogicalDateService.defaultRolloverHour,
            updatedAt: ISO8601DateFormatter().string(from: Date())
        )
        self.categories = InitialSeedData.defaultCategories
        self.activities = InitialSeedData.defaultActivities
        self.monthlyLogs = [:]
        saveLocalSnapshot()
    }

    // MARK: - Toggle Diario con Algoritmo de Coalescencia (350 ms Debounce + Epoch Guard + Respaldo en Disco)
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

        // Incrementar época de mutación, fusionar y respaldar en disco ante fallos/offline/cuota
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
        guard Date() >= quotaBackoffUntil,
              Date().timeIntervalSince(lastFullPullAt) >= 20 else {
            return
        }
        Task { @MainActor in
            await flushCoalescedToggles()
            await pullRemoteChanges(seedIfEmpty: false, ignoreCooldown: false)
        }
    }

    func forceSyncNow() {
        quotaBackoffUntil = .distantPast
        Task { @MainActor in
            await flushCoalescedToggles()
            await pullRemoteChanges(seedIfEmpty: true, ignoreCooldown: true)
        }
    }

    private func flushCoalescedToggles() async {
        guard !pendingToggles.isEmpty, Date() >= quotaBackoffUntil else { return }
        inFlightWrites += 1
        defer { inFlightWrites -= 1 }

        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let snapshotEntries = pendingToggles
        let groupedByMonth = Dictionary(grouping: snapshotEntries.values, by: \.yearMonth)
        let commitURL = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents:commit")!

        for (ym, entries) in groupedByMonth {
            let docId = "logs_\(ym.replacingOccurrences(of: "-", with: "_"))"
            let docName = "projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)/activity_logs/\(docId)"

            var transforms: [[String: Any]] = []
            let groupedByDay = Dictionary(grouping: entries, by: \.dayKey)

            for (dk, dayEntries) in groupedByDay {
                let toAdd = Array(Set(dayEntries.filter(\.isCompleted).map(\.activityId)))
                let toRemove = Array(Set(dayEntries.filter { !$0.isCompleted }.map(\.activityId)))

                if !toAdd.isEmpty {
                    transforms.append([
                        "fieldPath": "days.`\(dk)`",
                        "appendMissingElements": [
                            "values": toAdd.map { ["stringValue": $0] }
                        ]
                    ])
                }
                if !toRemove.isEmpty {
                    transforms.append([
                        "fieldPath": "days.`\(dk)`",
                        "removeAllFromArray": [
                            "values": toRemove.map { ["stringValue": $0] }
                        ]
                    ])
                }
            }

            if !transforms.isEmpty {
                let start = Date()
                let payload: [String: Any] = [
                    "writes": [
                        [
                            "update": [
                                "name": docName,
                                "fields": [
                                    "yearMonth": ["stringValue": ym],
                                    "lastModifiedBy": ["stringValue": "iOS"],
                                    "updatedAt": ["stringValue": ISO8601DateFormatter().string(from: Date())]
                                ]
                            ],
                            "updateMask": [
                                "fieldPaths": ["yearMonth", "lastModifiedBy", "updatedAt"]
                            ]
                        ],
                        [
                            "transform": [
                                "document": docName,
                                "fieldTransforms": transforms
                            ]
                        ]
                    ]
                ]

                do {
                    _ = try await sendJSONRequest(url: commitURL, method: "POST", token: token, payload: payload)
                    let ms = Int(Date().timeIntervalSince(start) * 1000)
                    isOnline = true
                    syncStatusText = "iOS · \(ms)ms"
                    lastLocalMutationAt = Date()

                    // Solo limpiar las entradas locales después de confirmar HTTP 2xx en Firestore
                    for entry in entries {
                        let k = "\(entry.yearMonth):\(entry.dayKey):\(entry.activityId)"
                        if let current = pendingToggles[k], current.epoch == entry.epoch {
                            pendingToggles.removeValue(forKey: k)
                        }
                    }
                    savePendingTogglesToDisk()
                } catch {
                    isOnline = false
                    syncStatusText = "Offline"
                }
            }
        }
    }

    // MARK: - ABM de Actividades y Categorías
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
        Task {
            await upsertRemoteActivity(target)
        }
    }

    func setActivityArchived(_ activityId: String, isArchived: Bool) {
        guard let idx = activities.firstIndex(where: { $0.id == activityId }) else { return }
        mutationEpoch += 1
        lastLocalMutationAt = Date()
        activities[idx].isArchived = isArchived
        activities[idx].archivedAt = isArchived ? ISO8601DateFormatter().string(from: Date()) : nil
        let target = activities[idx]

        saveLocalSnapshot()
        Task {
            await upsertRemoteActivity(target)
        }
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

        if var currentBarIds = bottomBarCategoryIds {
            currentBarIds.append(cat.id)
            bottomBarCategoryIds = currentBarIds
            UserDefaults.standard.set(currentBarIds, forKey: bottomBarIdsKey)
        }

        saveLocalSnapshot()

        Task {
            await upsertRemoteCategory(cat)
        }
    }

    func updateCategoryIcon(categoryId: String, icon: String) {
        guard let idx = categories.firstIndex(where: { $0.id == categoryId }) else { return }
        mutationEpoch += 1
        lastLocalMutationAt = Date()
        categories[idx].icon = icon
        let updated = categories[idx]
        saveLocalSnapshot()

        Task {
            await upsertRemoteCategory(updated)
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

        let moved = ordered.remove(at: fromIdx)
        ordered.insert(moved, at: toIdx)

        for (i, cat) in ordered.enumerated() {
            if let masterIdx = categories.firstIndex(where: { $0.id == cat.id }) {
                categories[masterIdx].order = i + 1
            }
        }
    }

    func persistCategoryOrder() {
        mutationEpoch += 1
        lastLocalMutationAt = Date()
        saveLocalSnapshot()
        let snapshotCats = activeCategories
        Task {
            for cat in snapshotCats {
                await upsertRemoteCategory(cat)
            }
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

    // MARK: - Pull con Barrera de Época y Cuota Spark (1 lectura/min + backoff 429)
    private func pullCurrentMonthLogsOnly() async {
        guard Date() >= quotaBackoffUntil else { return }
        guard pendingToggles.isEmpty && inFlightWrites == 0 else { return }
        guard Date().timeIntervalSince(lastLocalMutationAt) >= 3.0 else { return }

        let epochAtStart = mutationEpoch
        let start = Date()
        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let today = LogicalDateService.logicalToday(rolloverHour: config.dayRolloverHour)
        let ym = LogicalDateService.yearMonthKey(from: today)
        let docId = LogicalDateService.documentId(from: today)
        let url = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)/activity_logs/\(docId)")!

        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        guard let (data, resp) = try? await URLSession.shared.data(for: req),
              let http = resp as? HTTPURLResponse else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        if http.statusCode == 429 {
            quotaBackoffUntil = Date().addingTimeInterval(300)
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        guard mutationEpoch == epochAtStart && pendingToggles.isEmpty else { return }

        var latestOrigin = "iOS"
        if http.statusCode == 404 {
            monthlyLogs.removeValue(forKey: ym)
        } else if (200..<300).contains(http.statusCode),
                  let doc = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            let (parsedMap, origin) = parseMonthlyLogs([doc])
            if let monthLog = parsedMap[ym] ?? parsedMap.values.first {
                monthlyLogs[ym] = monthLog
            }
            if !origin.isEmpty { latestOrigin = origin }
        } else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        saveLocalSnapshot()
        let ms = Int(Date().timeIntervalSince(start) * 1000)
        isOnline = true
        syncStatusText = "\(latestOrigin) · \(ms)ms"
    }

    private func pullRemoteChanges(seedIfEmpty: Bool, ignoreCooldown: Bool) async {
        if !ignoreCooldown {
            if Date() < quotaBackoffUntil { return }
            if !pendingToggles.isEmpty || inFlightWrites > 0 {
                return
            }
            if Date().timeIntervalSince(lastLocalMutationAt) < 3.0 {
                return
            }
        }

        let epochAtStart = mutationEpoch
        let start = Date()
        guard let token = await validIdToken(), let uid = currentUid else {
            isOnline = false
            syncStatusText = "Offline"
            return
        }

        let baseURL = "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)"

        if let catsJSON = try? await getJSON(url: URL(string: "\(baseURL)/categories?pageSize=100")!, token: token) {
            if let docs = catsJSON["documents"] as? [[String: Any]], !docs.isEmpty {
                let parsed = parseCategories(docs)
                if !parsed.isEmpty, mutationEpoch == epochAtStart {
                    self.categories = parsed.sorted { $0.order < $1.order }
                }
            } else if seedIfEmpty {
                await seedInitialData(uid: uid, token: token)
            }
        }

        if let actsJSON = try? await getJSON(url: URL(string: "\(baseURL)/activities?pageSize=200")!, token: token),
           let docs = actsJSON["documents"] as? [[String: Any]], !docs.isEmpty {
            let parsed = parseActivities(docs)
            if !parsed.isEmpty, mutationEpoch == epochAtStart {
                self.activities = parsed.sorted { $0.order < $1.order }
            }
        }

        var latestOrigin = "iOS"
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
            if !origin.isEmpty {
                latestOrigin = origin
            }
        } else {
            self.monthlyLogs = [:]
        }

        saveLocalSnapshot()
        lastFullPullAt = Date()
        let ms = Int(Date().timeIntervalSince(start) * 1000)
        self.isOnline = true
        self.syncStatusText = "\(latestOrigin) · \(ms)ms"
    }

    private func seedInitialData(uid: String, token: String) async {
        for cat in categories {
            await upsertRemoteCategory(cat)
        }
        for act in activities {
            await upsertRemoteActivity(act)
        }
    }

    private func upsertRemoteCategory(_ cat: CategoryItem) async {
        inFlightWrites += 1
        defer { inFlightWrites -= 1 }
        guard let token = await validIdToken(), let uid = currentUid else { return }
        let url = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)/categories/\(cat.id)")!
        let payload: [String: Any] = [
            "fields": [
                "id": ["stringValue": cat.id],
                "name": ["stringValue": cat.name],
                "icon": ["stringValue": cat.icon],
                "order": ["integerValue": "\(cat.order)"],
                "isArchived": ["booleanValue": cat.isArchived],
                "createdAt": ["stringValue": cat.createdAt]
            ]
        ]
        if (try? await sendJSONRequest(url: url, method: "PATCH", token: token, payload: payload)) != nil {
            lastLocalMutationAt = Date()
        }
    }

    private func upsertRemoteActivity(_ act: ActivityItem) async {
        inFlightWrites += 1
        defer { inFlightWrites -= 1 }
        guard let token = await validIdToken(), let uid = currentUid else { return }
        let url = URL(string: "https://firestore.googleapis.com/v1/projects/\(Self.projectId)/databases/(default)/documents/users/\(uid)/activities/\(act.id)")!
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
            "lastModifiedBy": ["stringValue": "iOS"]
        ]
        if let archivedAt = act.archivedAt {
            fields["archivedAt"] = ["stringValue": archivedAt]
        }

        if (try? await sendJSONRequest(url: url, method: "PATCH", token: token, payload: ["fields": fields])) != nil {
            lastLocalMutationAt = Date()
        }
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

    private func getJSON(url: URL, token: String) async throws -> [String: Any] {
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        let (data, resp) = try await URLSession.shared.data(for: req)
        if let http = resp as? HTTPURLResponse, http.statusCode == 429 {
            quotaBackoffUntil = Date().addingTimeInterval(300)
            throw URLError(.badServerResponse)
        }
        guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode),
              let json = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw URLError(.badServerResponse)
        }
        return json
    }

    private func sendJSONRequest(url: URL, method: String, token: String, payload: [String: Any]) async throws -> [String: Any] {
        var req = URLRequest(url: url)
        req.httpMethod = method
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try JSONSerialization.data(withJSONObject: payload)
        let (data, resp) = try await URLSession.shared.data(for: req)
        if let http = resp as? HTTPURLResponse, http.statusCode == 429 {
            quotaBackoffUntil = Date().addingTimeInterval(300)
            throw URLError(.badServerResponse)
        }
        guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode) else {
            throw URLError(.badServerResponse)
        }
        return (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
    }

    private func startPollingLoop() {
        pollTask?.cancel()
        pollTask = Task { @MainActor in
            var tick = 0
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 60_000_000_000)
                if Task.isCancelled { break }
                if Date() < quotaBackoffUntil { continue }

                if !pendingToggles.isEmpty && Date().timeIntervalSince(lastLocalMutationAt) >= 0.35 {
                    await flushCoalescedToggles()
                }
                tick += 1
                if tick % 10 == 0 {
                    await pullRemoteChanges(seedIfEmpty: false, ignoreCooldown: false)
                } else {
                    await pullCurrentMonthLogsOnly()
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

    private struct LocalSnapshotEnvelope: Codable {
        var config: UserConfig
        var categories: [CategoryItem]
        var activities: [ActivityItem]
        var monthlyLogs: [String: MonthlyActivityLog]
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
    }

    private func saveLocalSnapshot() {
        let envelope = LocalSnapshotEnvelope(
            config: config,
            categories: categories,
            activities: activities,
            monthlyLogs: monthlyLogs
        )
        if let data = try? JSONEncoder().encode(envelope) {
            try? data.write(to: localCacheURL, options: .atomic)
        }
    }
}
