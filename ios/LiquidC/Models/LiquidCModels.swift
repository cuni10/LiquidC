import Foundation
import SwiftUI

// MARK: - Paleta Oficial LiquidC (#000000 / #08080A + #ccff11)
extension Color {
    static let liquidBlack = Color(red: 0.0, green: 0.0, blue: 0.0)
    static let liquidDeepSurface = Color(red: 8.0 / 255.0, green: 8.0 / 255.0, blue: 10.0 / 255.0)
    static let liquidCardSurface = Color(red: 14.0 / 255.0, green: 14.0 / 255.0, blue: 19.0 / 255.0).opacity(0.86)
    /// Color de acento exclusivo verde-lima fluorescente (#ccff11)
    static let neonLime = Color(red: 204.0 / 255.0, green: 1.0, blue: 17.0 / 255.0)
}

// MARK: - Modelos de Dominio Puros (Swift 6 Strict Concurrency: Sendable + Codable)
// Nota de arquitectura: Se evita @DocumentID para garantizar conformidad 100% Sendable en Swift 6
// y compatibilidad 1:1 con el serializador JSON de C# en Windows 11.

struct UserConfig: Codable, Sendable, Equatable {
    var firstUseDate: String
    var dayRolloverHour: Int
    var updatedAt: String
}

struct CategoryItem: Codable, Sendable, Identifiable, Equatable {
    var id: String
    var name: String
    var order: Int
    var isArchived: Bool
    var createdAt: String
}

struct AttachmentItem: Codable, Sendable, Identifiable, Equatable {
    var id: String { url }
    var name: String
    var url: String
    var type: String // "pdf" | "image"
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

// MARK: - Semilla Inicial Integrada (3 Categorías y 9 Actividades)
enum InitialSeedData {
    static let defaultCategories: [CategoryItem] = [
        CategoryItem(id: "cat_fisica", name: "Actividad Física", order: 1, isArchived: false, createdAt: "2026-11-15T20:00:00Z"),
        CategoryItem(id: "cat_pc", name: "PC / Creación y Desarrollo", order: 2, isArchived: false, createdAt: "2026-11-15T20:00:00Z"),
        CategoryItem(id: "cat_estudio", name: "Estudio", order: 3, isArchived: false, createdAt: "2026-11-15T20:00:00Z")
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
