import Foundation
import SwiftUI

// MARK: - Tokens de Diseño PulseHabits + Liquid Glass
extension Color {
    static let liquidBlack = Color(red: 13.0 / 255.0, green: 14.0 / 255.0, blue: 18.0 / 255.0) // #0D0E12 surface
    static let liquidDeepSurface = Color(red: 18.0 / 255.0, green: 19.0 / 255.0, blue: 24.0 / 255.0) // #121318 surface-container-low
    static let liquidCardSurface = Color(red: 22.0 / 255.0, green: 24.0 / 255.0, blue: 30.0 / 255.0).opacity(0.92) // #16181E surface-container
    static let surfaceContainerHigh = Color(red: 30.0 / 255.0, green: 33.0 / 255.0, blue: 41.0 / 255.0) // #1E2129 surface-container-high
    static let onSurface = Color(red: 242.0 / 255.0, green: 244.0 / 255.0, blue: 247.0 / 255.0) // #F2F4F7
    static let onSurfaceVariant = Color(red: 148.0 / 255.0, green: 153.0 / 255.0, blue: 166.0 / 255.0) // #9499A6
    static let outlineStroke = Color(red: 52.0 / 255.0, green: 56.0 / 255.0, blue: 68.0 / 255.0) // #343844
    static let outlineVariantStroke = Color(red: 35.0 / 255.0, green: 38.0 / 255.0, blue: 47.0 / 255.0) // #23262F
    static let neonLime = Color(red: 184.0 / 255.0, green: 245.0 / 255.0, blue: 0.0 / 255.0) // #B8F500 primary
}

struct UserConfig: Codable, Sendable, Equatable {
    var firstUseDate: String
    var dayRolloverHour: Int
    var sidebarCategoryIds: [String]?
    var logsRev: String
    var categoriesRev: String
    var activitiesRev: String
    var configRev: String
    var updatedAt: String

    enum CodingKeys: String, CodingKey {
        case firstUseDate, dayRolloverHour, sidebarCategoryIds
        case logsRev, categoriesRev, activitiesRev, configRev, updatedAt
    }

    init(
        firstUseDate: String,
        dayRolloverHour: Int,
        sidebarCategoryIds: [String]? = nil,
        logsRev: String = "",
        categoriesRev: String = "",
        activitiesRev: String = "",
        configRev: String = "",
        updatedAt: String
    ) {
        self.firstUseDate = firstUseDate
        self.dayRolloverHour = dayRolloverHour
        self.sidebarCategoryIds = sidebarCategoryIds
        self.logsRev = logsRev
        self.categoriesRev = categoriesRev
        self.activitiesRev = activitiesRev
        self.configRev = configRev
        self.updatedAt = updatedAt
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        firstUseDate = try c.decode(String.self, forKey: .firstUseDate)
        dayRolloverHour = try c.decode(Int.self, forKey: .dayRolloverHour)
        sidebarCategoryIds = try? c.decodeIfPresent([String].self, forKey: .sidebarCategoryIds)
        logsRev = (try? c.decodeIfPresent(String.self, forKey: .logsRev)) ?? ""
        categoriesRev = (try? c.decodeIfPresent(String.self, forKey: .categoriesRev)) ?? ""
        activitiesRev = (try? c.decodeIfPresent(String.self, forKey: .activitiesRev)) ?? ""
        configRev = (try? c.decodeIfPresent(String.self, forKey: .configRev)) ?? ""
        updatedAt = try c.decode(String.self, forKey: .updatedAt)
    }
}

struct CategoryItem: Codable, Sendable, Identifiable, Equatable {
    var id: String
    var name: String
    var icon: String
    var order: Int
    var isArchived: Bool
    var createdAt: String

    enum CodingKeys: String, CodingKey {
        case id, name, icon, order, isArchived, createdAt
    }

    init(id: String, name: String, icon: String = "", order: Int, isArchived: Bool, createdAt: String) {
        self.id = id
        self.name = name
        self.icon = icon
        self.order = order
        self.isArchived = isArchived
        self.createdAt = createdAt
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(String.self, forKey: .id)
        name = try c.decode(String.self, forKey: .name)
        icon = (try? c.decodeIfPresent(String.self, forKey: .icon)) ?? ""
        order = try c.decode(Int.self, forKey: .order)
        isArchived = try c.decode(Bool.self, forKey: .isArchived)
        createdAt = try c.decode(String.self, forKey: .createdAt)
    }
}

struct AttachmentItem: Codable, Sendable, Identifiable, Equatable {
    var id: String { url }
    var name: String
    var url: String
    var type: String
}

struct ActivityItem: Codable, Sendable, Identifiable, Equatable {
    var id: String
    var categoryId: String
    var name: String
    var order: Int
    var hasDetail: Bool
    var markdownContent: String
    var attachments: [AttachmentItem]
    var isArchived: Bool
    var createdAt: String
    var archivedAt: String?

    var effectiveHasDetail: Bool {
        hasDetail || !markdownContent.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || !attachments.isEmpty
    }
}

struct MonthlyActivityLog: Codable, Sendable, Equatable {
    var yearMonth: String
    var days: [String: [String]]
    var updatedAt: String
}

enum InitialSeedData {
    static let defaultCategories: [CategoryItem] = [
        CategoryItem(id: "cat_fisica", name: "Actividad Física", icon: "dumbbell", order: 1, isArchived: false, createdAt: "2026-11-15T20:00:00Z"),
        CategoryItem(id: "cat_pc", name: "PC / Creación y Desarrollo", icon: "code_square", order: 2, isArchived: false, createdAt: "2026-11-15T20:00:00Z"),
        CategoryItem(id: "cat_estudio", name: "Estudio", icon: "book_bookmark", order: 3, isArchived: false, createdAt: "2026-11-15T20:00:00Z")
    ]

    static let defaultActivities: [ActivityItem] = [
        ActivityItem(
            id: "act_movilidad",
            categoryId: "cat_fisica",
            name: "Rutina de movilidad",
            order: 1,
            hasDetail: true,
            markdownContent: """
            # Rutina de Movilidad Articular y Descompresión (12 - 15 min)

            > **Objetivo:** Descomprimir columna, abrir caderas y activar cintura escapular tras horas de escritorio / programación.

            ## 1. Columna y Cuello (3 min)
            * **Respiración diafragmática + retracción cervical:** 8 repeticiones lentas.
            * **Gato - Camello (Cat-Cow):** 12 repeticiones fluidas enfocadas en extensión torácica.
            * **Rotación torácica en cuadrupedia (Thread the Needle):** 8 repeticiones por lado.

            ## 2. Caderas y Tren Inferior (6 min)
            * **Transiciones 90/90 de cadera:** 10 transiciones controladas.
            * **Estocada profunda con apertura (World's Greatest Stretch):** 6 por pierna.
            * **Sentadilla profunda isométrica (Asian Squat):** Acumular **90 segundos**.

            ## 3. Hombros y Muñecas (4 min)
            * **CARs de hombro:** 5 círculos lentos por brazo.
            * **Carga progresiva de muñecas:** 45 seg dorso + 45 seg palma.
            * **Colgado pasivo en barra (Dead Hang):** 45 - 60 segundos.
            """,
            attachments: [],
            isArchived: false,
            createdAt: "2026-11-15T20:00:00Z",
            archivedAt: nil
        ),
        ActivityItem(
            id: "act_ejercicio_casa",
            categoryId: "cat_fisica",
            name: "Rutina de ejercicio en casa",
            order: 2,
            hasDetail: true,
            markdownContent: """
            # Rutina de Ejercicio en Casa — Fuerza & Control Corporal

            > **Formato:** 3 a 4 vueltas por bloques. Descanso de 60-90 seg entre bloques.

            ## Bloque A: Empuje y Tracción Superior
            1. **Flexiones de brazos (Push-ups) tempo 3-1-1:** `12 a 15 reps`.
            2. **Dominadas / Remo invertido:** `8 a 12 reps`.
            3. **Fondos o Pike Push-ups:** `8 a 10 reps`.

            ## Bloque B: Piernas y Potencia Unilateral
            1. **Sentadilla Búlgara:** `10 reps por pierna`.
            2. **Hip Thrust unilateral:** `12 reps por pierna` (2 seg pausa arriba).
            3. **Elevación de gemelos lenta:** `15 a 20 reps`.

            ## Bloque C: Core y Estabilidad
            1. **Hollow Body Hold:** `40 seg`.
            2. **Plancha lateral dinámica:** `30 seg por lado`.
            3. **Elevaciones de piernas:** `12 reps`.
            """,
            attachments: [],
            isArchived: false,
            createdAt: "2026-11-15T20:00:00Z",
            archivedAt: nil
        ),
        ActivityItem(id: "act_correr", categoryId: "cat_fisica", name: "Salir a correr", order: 3, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_programacion", categoryId: "cat_pc", name: "Programación / Desarrollo de aplicaciones", order: 1, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_edicion_video", categoryId: "cat_pc", name: "Edición de videos", order: 2, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_streaming", categoryId: "cat_pc", name: "Streaming", order: 3, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_ingles", categoryId: "cat_estudio", name: "Inglés", order: 1, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_ia", categoryId: "cat_estudio", name: "Inteligencia Artificial", order: 2, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil),
        ActivityItem(id: "act_paradigmas", categoryId: "cat_estudio", name: "Paradigmas de programación", order: 3, hasDetail: false, markdownContent: "", attachments: [], isArchived: false, createdAt: "2026-11-15T20:00:00Z", archivedAt: nil)
    ]
}
