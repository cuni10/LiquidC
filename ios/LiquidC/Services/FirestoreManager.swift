import Foundation
import SwiftUI
@preconcurrency import FirebaseCore
@preconcurrency import FirebaseAuth
@preconcurrency import FirebaseFirestore
@preconcurrency import FirebaseStorage

/// Gestor centralizado de estado Optimistic UI (0 ms percibidos) y sincronización
/// en tiempo real con Cloud Firestore (SDK v13.2.0 vía SPM) y Firebase Storage.
@MainActor
final class FirestoreManager: ObservableObject {
    @Published var config: UserConfig
    @Published var categories: [CategoryItem]
    @Published var activities: [ActivityItem]
    @Published var monthlyLogs: [String: MonthlyActivityLog]

    @Published var selectedDate: Date
    @Published var activeCategoryFilterId: String? = nil
    @Published var syncStatusText: String = "Caché local activa (0 ms)"
    @Published var currentUserEmail: String? = nil

    private var categoriesListener: ListenerRegistration?
    private var activitiesListener: ListenerRegistration?
    private var logsListener: ListenerRegistration?
    private let localCacheURL: URL

    init() {
        let docs = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        self.localCacheURL = docs.appendingPathComponent("liquidc_local_snapshot.json")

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

        loadLocalSnapshot()
        configureFirebaseIfAvailable()
    }

    var isSelectedDateEditable: Bool {
        LogicalDateService.isEditable(selectedDate, rolloverHour: config.dayRolloverHour)
    }

    var activeCategories: [CategoryItem] {
        categories.filter { !$0.isArchived }.sorted { $0.order < $1.order }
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

    // MARK: - Optimistic UI Toggle (0 ms percibidos + escritura atómica ArrayUnion/ArrayRemove)
    func toggleActivity(_ activityId: String) {
        guard isSelectedDateEditable else { return }

        let ym = LogicalDateService.yearMonthKey(from: selectedDate)
        let dk = LogicalDateService.dayKey(from: selectedDate)
        let docId = LogicalDateService.documentId(from: selectedDate)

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

        // Sincronización en segundo plano con Firestore usando FieldValue.arrayUnion / arrayRemove
        guard FirebaseApp.app() != nil, let uid = Auth.auth().currentUser?.uid else { return }
        let docRef = Firestore.firestore()
            .collection("users").document(uid)
            .collection("activity_logs").document(docId)

        let atomicFieldOp: Any = isNowCompleted
            ? FieldValue.arrayUnion([activityId])
            : FieldValue.arrayRemove([activityId])

        docRef.setData([
            "yearMonth": ym,
            "days": [dk: atomicFieldOp],
            "lastModifiedBy": "iOS 26",
            "updatedAt": log.updatedAt
        ], merge: true)
    }

    // MARK: - ABM de Actividades, Categorías y Soft Delete
    func saveActivity(
        existingId: String?,
        name: String,
        categoryId: String,
        markdownContent: String,
        attachments: [AttachmentItem]
    ) {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }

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
        pushActivityToFirestore(target)
    }

    func setActivityArchived(_ activityId: String, isArchived: Bool) {
        guard let idx = activities.firstIndex(where: { $0.id == activityId }) else { return }
        activities[idx].isArchived = isArchived
        activities[idx].archivedAt = isArchived ? ISO8601DateFormatter().string(from: Date()) : nil
        let target = activities[idx]

        saveLocalSnapshot()
        pushActivityToFirestore(target)
    }

    func createCategory(name: String) {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }

        let nextOrder = (categories.map(\.order).max() ?? 0) + 1
        let cat = CategoryItem(
            id: "cat_\(UUID().uuidString.prefix(8).lowercased())",
            name: trimmed,
            order: nextOrder,
            isArchived: false,
            createdAt: ISO8601DateFormatter().string(from: Date())
        )
        categories.append(cat)
        saveLocalSnapshot()

        guard FirebaseApp.app() != nil, let uid = Auth.auth().currentUser?.uid else { return }
        Firestore.firestore()
            .collection("users").document(uid)
            .collection("categories").document(cat.id)
            .setData([
                "id": cat.id,
                "name": cat.name,
                "order": cat.order,
                "isArchived": cat.isArchived,
                "createdAt": cat.createdAt
            ], merge: true)
    }

    // MARK: - Subida de Archivos Adjuntos a Firebase Storage (5 GB Spark Plan)
    func uploadAttachment(activityId: String, fileName: String, data: Data, contentType: String) async throws -> AttachmentItem {
        guard FirebaseApp.app() != nil, let uid = Auth.auth().currentUser?.uid else {
            throw NSError(domain: "LiquidC", code: 401, userInfo: [NSLocalizedDescriptionKey: "Iniciá sesión en Firebase primero."])
        }

        let storageRef = Storage.storage().reference()
            .child("users/\(uid)/attachments/\(activityId)/\(fileName)")

        let metadata = StorageMetadata()
        metadata.contentType = contentType

        _ = try await storageRef.putDataAsync(data, metadata: metadata)
        let downloadURL = try await storageRef.downloadURL()

        let type = fileName.lowercased().hasSuffix(".pdf") ? "pdf" : "image"
        return AttachmentItem(name: fileName, url: downloadURL.absoluteString, type: type)
    }

    // MARK: - Firebase Auth & Listeners onSnapshot
    func signIn(email: String, password: String) async throws {
        if FirebaseApp.app() == nil {
            FirebaseApp.configure()
        }
        do {
            let result = try await Auth.auth().signIn(withEmail: email, password: password)
            currentUserEmail = result.user.email
            startRealtimeListeners(uid: result.user.uid)
        } catch {
            let created = try await Auth.auth().createUser(withEmail: email, password: password)
            currentUserEmail = created.user.email
            startRealtimeListeners(uid: created.user.uid)
        }
    }

    private func configureFirebaseIfAvailable() {
        guard Bundle.main.path(forResource: "GoogleService-Info", ofType: "plist") != nil else {
            syncStatusText = "Modo Local (GoogleService-Info.plist pendiente)"
            return
        }

        if FirebaseApp.app() == nil {
            FirebaseApp.configure()
        }

        let settings = Firestore.firestore().settings
        settings.cacheSettings = PersistentCacheSettings()
        Firestore.firestore().settings = settings

        if let user = Auth.auth().currentUser {
            currentUserEmail = user.email
            startRealtimeListeners(uid: user.uid)
        } else {
            syncStatusText = "Conectando a liquidc-cuni..."
            Task { @MainActor in
                do {
                    try await self.signIn(email: "sync@liquidc.local", password: "LiquidC_Sync_2026!#99")
                } catch {
                    self.syncStatusText = "Error Auth: \(error.localizedDescription)"
                }
            }
        }
    }

    private func startRealtimeListeners(uid: String) {
        categoriesListener?.remove()
        activitiesListener?.remove()
        logsListener?.remove()

        let userRoot = Firestore.firestore().collection("users").document(uid)

        categoriesListener = userRoot.collection("categories").addSnapshotListener { [weak self] snapshot, _ in
            guard let self, let docs = snapshot?.documents else { return }
            Task { @MainActor in
                if docs.isEmpty {
                    self.seedInitialFirestoreData(userRoot: userRoot)
                    return
                }
                let parsed: [CategoryItem] = docs.compactMap { doc in
                    let d = doc.data()
                    return CategoryItem(
                        id: d["id"] as? String ?? doc.documentID,
                        name: d["name"] as? String ?? "",
                        order: d["order"] as? Int ?? 1,
                        isArchived: d["isArchived"] as? Bool ?? false,
                        createdAt: d["createdAt"] as? String ?? ""
                    )
                }
                if !parsed.isEmpty {
                    self.categories = parsed.sorted { $0.order < $1.order }
                    self.saveLocalSnapshot()
                }
            }
        }

        activitiesListener = userRoot.collection("activities").addSnapshotListener { [weak self] snapshot, _ in
            guard let self, let docs = snapshot?.documents, !docs.isEmpty else { return }
            Task { @MainActor in
                let parsed: [ActivityItem] = docs.compactMap { doc in
                    let d = doc.data()
                    let rawAtt = d["attachments"] as? [[String: Any]] ?? []
                    let attachments = rawAtt.map { item in
                        AttachmentItem(
                            name: item["name"] as? String ?? "",
                            url: item["url"] as? String ?? "",
                            type: item["type"] as? String ?? "pdf"
                        )
                    }
                    return ActivityItem(
                        id: d["id"] as? String ?? doc.documentID,
                        categoryId: d["categoryId"] as? String ?? "",
                        name: d["name"] as? String ?? "",
                        order: d["order"] as? Int ?? 1,
                        hasDetail: d["hasDetail"] as? Bool ?? false,
                        markdownContent: d["markdownContent"] as? String ?? "",
                        attachments: attachments,
                        isArchived: d["isArchived"] as? Bool ?? false,
                        createdAt: d["createdAt"] as? String ?? "",
                        archivedAt: d["archivedAt"] as? String
                    )
                }
                self.activities = parsed.sorted { $0.order < $1.order }
                self.saveLocalSnapshot()
            }
        }

        logsListener = userRoot.collection("activity_logs").addSnapshotListener { [weak self] snapshot, _ in
            guard let self, let docs = snapshot?.documents else { return }
            Task { @MainActor in
                var latestOrigin = "Cloud"
                var latestTime = ""
                for doc in docs {
                    let d = doc.data()
                    let ym = d["yearMonth"] as? String ?? doc.documentID.replacingOccurrences(of: "logs_", with: "").replacingOccurrences(of: "_", with: "-")
                    let rawDays = d["days"] as? [String: [String]] ?? [:]
                    let updatedAt = d["updatedAt"] as? String ?? ""
                    let origin = d["lastModifiedBy"] as? String ?? "Cloud"
                    if updatedAt >= latestTime {
                        latestTime = updatedAt
                        latestOrigin = origin
                    }
                    self.monthlyLogs[ym] = MonthlyActivityLog(yearMonth: ym, days: rawDays, updatedAt: updatedAt)
                }
                let uidShort = String(uid.prefix(6))
                self.syncStatusText = "🟢 Cloud OK (UID \(uidShort)) · Últ. cambio: \(latestOrigin)"
                self.saveLocalSnapshot()
            }
        }
    }

    private func pushActivityToFirestore(_ act: ActivityItem) {
        guard FirebaseApp.app() != nil, let uid = Auth.auth().currentUser?.uid else { return }
        let attDicts = act.attachments.map { ["name": $0.name, "url": $0.url, "type": $0.type] }
        Firestore.firestore()
            .collection("users").document(uid)
            .collection("activities").document(act.id)
            .setData([
                "id": act.id,
                "categoryId": act.categoryId,
                "name": act.name,
                "order": act.order,
                "hasDetail": act.hasDetail,
                "markdownContent": act.markdownContent,
                "attachments": attDicts,
                "isArchived": act.isArchived,
                "createdAt": act.createdAt,
                "archivedAt": act.archivedAt as Any
            ], merge: true)
    }

    private func seedInitialFirestoreData(userRoot: DocumentReference) {
        let batch = Firestore.firestore().batch()
        let cfgRef = userRoot.collection("config").document("main")
        batch.setData([
            "firstUseDate": config.firstUseDate,
            "dayRolloverHour": config.dayRolloverHour,
            "updatedAt": config.updatedAt
        ], forDocument: cfgRef, merge: true)

        for cat in categories {
            let ref = userRoot.collection("categories").document(cat.id)
            batch.setData([
                "id": cat.id,
                "name": cat.name,
                "order": cat.order,
                "isArchived": cat.isArchived,
                "createdAt": cat.createdAt
            ], forDocument: ref, merge: true)
        }

        for act in activities {
            let ref = userRoot.collection("activities").document(act.id)
            batch.setData([
                "id": act.id,
                "categoryId": act.categoryId,
                "name": act.name,
                "order": act.order,
                "hasDetail": act.hasDetail,
                "markdownContent": act.markdownContent,
                "attachments": [],
                "isArchived": act.isArchived,
                "createdAt": act.createdAt
            ], forDocument: ref, merge: true)
        }

        batch.commit()
    }

    // MARK: - Persistencia Local JSON de Respaldo Instantáneo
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
