using System.Globalization;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Reservas.Dominio;

namespace AlxorCore.Reservas.Aplicacion;

/// <summary>
/// Evita que dos reservas activas coincidan en la misma mesa. Función pura: recibe las reservas cercanas.
/// Las canceladas y las no presentadas no ocupan; una reserva puede empezar justo cuando acaba otra.
/// </summary>
public static class DisponibilidadMesa
{
    public static Resultado Validar(
        IReadOnlyList<ReservaDto> cercanas, Guid? mesaId, DateTimeOffset inicio, DateTimeOffset fin, Guid? excluir = null)
    {
        ArgumentNullException.ThrowIfNull(cercanas);

        if (mesaId is null)
        {
            return Resultado.Ok();
        }

        var choque = cercanas.FirstOrDefault(r => r.Id != excluir
            && r.MesaId == mesaId
            && (r.Estado is nameof(EstadoReserva.Pendiente) or nameof(EstadoReserva.Confirmada) or nameof(EstadoReserva.Sentada))
            && r.FechaHora < fin
            && inicio < r.FechaHoraFin);

        return choque is null
            ? Resultado.Ok()
            : Resultado.Fallo(Error.Conflicto("reserva.mesa_ocupada",
                $"Esa mesa ya está reservada de {Hora(choque.FechaHora)} a {Hora(choque.FechaHoraFin)} ({choque.NombreCliente}). Elige otra mesa u otra hora."));
    }

    private static string Hora(DateTimeOffset instante) =>
        HoraLocal.De(instante).ToString("HH:mm", CultureInfo.InvariantCulture);
}
