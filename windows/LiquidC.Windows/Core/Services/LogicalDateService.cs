using System.Globalization;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Centraliza la regla de día lógico con corte a las 04:00 AM (trasnoche),
/// la validación de edición acotada únicamente a Hoy y Ayer, y el cálculo
/// de crecimiento progresivo de la grilla estilo GitHub (14 días -> 365 días).
/// </summary>
public static class LogicalDateService
{
    public const int DefaultRolloverHour = 4;

    /// <summary>
    /// Devuelve la fecha lógica actual aplicando el corte de las 04:00 AM en hora local.
    /// Si son las 02:30 AM del martes, sigue contando como lunes.
    /// </summary>
    public static DateOnly GetLogicalToday(int rolloverHour = DefaultRolloverHour)
    {
        DateTime shiftedLocal = DateTime.Now.AddHours(-rolloverHour);
        return DateOnly.FromDateTime(shiftedLocal);
    }

    public static DateOnly GetLogicalYesterday(int rolloverHour = DefaultRolloverHour)
        => GetLogicalToday(rolloverHour).AddDays(-1);

    /// <summary>
    /// Regla de negocio: Solo se permite marcar/desmarcar actividades en el día de Hoy y el de Ayer.
    /// Días anteriores son estrictamente de solo lectura.
    /// </summary>
    public static bool IsEditable(DateOnly targetDate, int rolloverHour = DefaultRolloverHour)
    {
        DateOnly today = GetLogicalToday(rolloverHour);
        DateOnly yesterday = today.AddDays(-1);
        return targetDate == today || targetDate == yesterday;
    }

    public static string ToYearMonthKey(DateOnly date)
        => $"{date.Year:D4}-{date.Month:D2}";

    public static string ToDocumentId(DateOnly date)
        => $"logs_{date.Year:D4}_{date.Month:D2}";

    public static string ToDayKey(DateOnly date)
        => $"{date.Day:D2}";

    public static DateOnly ParseDateOrToday(string? isoDate, int rolloverHour = DefaultRolloverHour)
    {
        if (!string.IsNullOrWhiteSpace(isoDate) &&
            DateOnly.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }
        return GetLogicalToday(rolloverHour);
    }

    /// <summary>
    /// Calcula el lunes de la semana a la que pertenece una fecha (ISO 8601: Lunes = inicio de columna).
    /// </summary>
    public static DateOnly GetStartOfWeekMonday(DateOnly date)
    {
        int diff = (7 + (date.DayOfWeek - DayOfWeek.Monday)) % 7;
        return date.AddDays(-diff);
    }

    /// <summary>
    /// Calcula la lista exacta de días visibles en la Grilla de Actividad Progresiva.
    /// - Rellena al menos `minWeeks` semanas completas (por defecto 12) terminando en la semana actual,
    ///   para mostrar las semanas lejanas a la izquierda y la semana actual a la derecha.
    /// - Se expande hasta un máximo de 52 semanas.
    /// </summary>
    public static IReadOnlyList<DateOnly> GetProgressiveGridDates(DateOnly firstUseDate, DateOnly logicalToday, int minWeeks = 12)
    {
        int clampedMinWeeks = Math.Clamp(minWeeks, 12, 52);
        DateOnly currentMonday = GetStartOfWeekMonday(logicalToday);
        DateOnly minLookbackMonday = currentMonday.AddDays(-(clampedMinWeeks - 1) * 7);

        DateOnly originMonday = GetStartOfWeekMonday(firstUseDate);
        if (originMonday > minLookbackMonday)
        {
            originMonday = minLookbackMonday;
        }

        DateOnly currentSunday = currentMonday.AddDays(6);
        int elapsedDays = currentSunday.DayNumber - originMonday.DayNumber + 1;

        int weeksNeeded = Math.Max(clampedMinWeeks, (int)Math.Ceiling(elapsedDays / 7.0));
        int totalDays = Math.Min(52 * 7, weeksNeeded * 7);

        DateOnly startDate = elapsedDays > 364
            ? currentMonday.AddDays(-51 * 7)
            : originMonday;

        var result = new List<DateOnly>(totalDays);
        for (int i = 0; i < totalDays; i++)
        {
            result.Add(startDate.AddDays(i));
        }

        return result;
    }
}
