namespace AlxorCore.Nucleo.Tiempo;

/// <summary>
/// Hora oficial de España (peninsular). Los instantes se guardan en UTC, pero el horario de un turno, la
/// fecha de un ticket o la hora de un correo son los del reloj del local: aquí se hace esa conversión.
/// </summary>
public static class HoraLocal
{
    private static readonly TimeZoneInfo Zona = ResolverZona();

    /// <summary>El mismo instante expresado en la hora del local.</summary>
    public static DateTimeOffset De(DateTimeOffset instante) => TimeZoneInfo.ConvertTime(instante, Zona);

    /// <summary>Fecha de hoy en el local (a las 00:30 en España ya es el día nuevo, aunque en UTC no).</summary>
    public static DateOnly Hoy(this IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return DateOnly.FromDateTime(De(reloj.AhoraUtc).DateTime);
    }

    /// <summary>Instante UTC en el que empieza un día en el local.</summary>
    public static DateTimeOffset InicioDelDia(DateOnly dia)
    {
        var medianoche = dia.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(medianoche, Zona.GetUtcOffset(medianoche)).ToUniversalTime();
    }

    private static TimeZoneInfo ResolverZona()
    {
        foreach (var id in new[] { "Europe/Madrid", "Romance Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Utc;
    }
}
