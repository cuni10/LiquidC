import Foundation

/// Centraliza la regla de día lógico con corte a las 04:00 AM (trasnoche),
/// la validación de edición únicamente para Hoy y Ayer, y el crecimiento
/// progresivo de la grilla estilo GitHub (14 días -> 365 días).
enum LogicalDateService {
    static let defaultRolloverHour: Int = 4

    private static var calendar: Calendar {
        var cal = Calendar(identifier: .iso8601)
        cal.timeZone = .current
        cal.firstWeekday = 2 // Lunes
        return cal
    }

    static func logicalToday(rolloverHour: Int = defaultRolloverHour) -> Date {
        let shifted = Date().addingTimeInterval(TimeInterval(-rolloverHour * 3600))
        return calendar.startOfDay(for: shifted)
    }

    static func logicalYesterday(rolloverHour: Int = defaultRolloverHour) -> Date {
        let today = logicalToday(rolloverHour: rolloverHour)
        return calendar.date(byAdding: .day, value: -1, to: today) ?? today
    }

    static func isEditable(_ date: Date, rolloverHour: Int = defaultRolloverHour) -> Bool {
        let target = calendar.startOfDay(for: date)
        let today = logicalToday(rolloverHour: rolloverHour)
        let yesterday = logicalYesterday(rolloverHour: rolloverHour)
        return target == today || target == yesterday
    }

    static func isoDateString(from date: Date) -> String {
        let comps = calendar.dateComponents([.year, .month, .day], from: date)
        return String(format: "%04d-%02d-%02d", comps.year ?? 2026, comps.month ?? 1, comps.day ?? 1)
    }

    static func yearMonthKey(from date: Date) -> String {
        let comps = calendar.dateComponents([.year, .month], from: date)
        return String(format: "%04d-%02d", comps.year ?? 2026, comps.month ?? 1)
    }

    static func documentId(from date: Date) -> String {
        let comps = calendar.dateComponents([.year, .month], from: date)
        return String(format: "logs_%04d_%02d", comps.year ?? 2026, comps.month ?? 1)
    }

    static func dayKey(from date: Date) -> String {
        let comps = calendar.dateComponents([.day], from: date)
        return String(format: "%02d", comps.day ?? 1)
    }

    static func parseISODate(_ iso: String, rolloverHour: Int = defaultRolloverHour) -> Date {
        let parts = iso.split(separator: "-").compactMap { Int($0) }
        guard parts.count == 3 else {
            return logicalToday(rolloverHour: rolloverHour)
        }
        var comps = DateComponents()
        comps.year = parts[0]
        comps.month = parts[1]
        comps.day = parts[2]
        return calendar.date(from: comps).map { calendar.startOfDay(for: $0) } ?? logicalToday(rolloverHour: rolloverHour)
    }

    static func startOfWeekMonday(for date: Date) -> Date {
        let start = calendar.startOfDay(for: date)
        let weekday = calendar.component(.weekday, from: start)
        let daysFromMonday = (weekday + 5) % 7
        return calendar.date(byAdding: .day, value: -daysFromMonday, to: start) ?? start
    }

    /// Devuelve el rango progresivo de fechas para la grilla estilo GitHub:
    /// - Rellena siempre al menos 12 semanas completas (84 días) terminando en la semana actual,
    ///   con las semanas lejanas a la izquierda y la actual a la derecha.
    /// - Si firstUseDate es anterior a 12 semanas, crece semana a semana hasta 52 semanas.
    static func progressiveGridDates(firstUseDateISO: String, rolloverHour: Int = defaultRolloverHour) -> [[Date]] {
        let today = logicalToday(rolloverHour: rolloverHour)
        let currentMonday = startOfWeekMonday(for: today)
        let minLookbackMonday = calendar.date(byAdding: .day, value: -11 * 7, to: currentMonday) ?? currentMonday

        let firstUse = parseISODate(firstUseDateISO, rolloverHour: rolloverHour)
        var originMonday = startOfWeekMonday(for: firstUse)
        if originMonday > minLookbackMonday {
            originMonday = minLookbackMonday
        }

        let currentSunday = calendar.date(byAdding: .day, value: 6, to: currentMonday) ?? today
        let elapsedDays = (calendar.dateComponents([.day], from: originMonday, to: currentSunday).day ?? 0) + 1
        let weeksNeeded = max(12, Int(ceil(Double(elapsedDays) / 7.0)))
        let totalDays = min(52 * 7, weeksNeeded * 7)

        let startDate: Date
        if elapsedDays > 364, let yearMonday = calendar.date(byAdding: .day, value: -51 * 7, to: currentMonday) {
            startDate = yearMonday
        } else {
            startDate = originMonday
        }

        var columns: [[Date]] = []
        var currentWeek: [Date] = []

        for offset in 0..<totalDays {
            if let d = calendar.date(byAdding: .day, value: offset, to: startDate) {
                currentWeek.append(d)
                if currentWeek.count == 7 {
                    columns.append(currentWeek)
                    currentWeek = []
                }
            }
        }
        if !currentWeek.isEmpty {
            columns.append(currentWeek)
        }

        return columns
    }
}
