using AlxorCore.Nucleo.Seguridad;

namespace AlxorCore.Identidad.Dominio;

/// <summary>
/// Tokens de cuenta de un solo uso (verificación de correo y restablecimiento de contraseña). Se
/// genera un valor aleatorio que se envía al usuario (por correo), y se almacena solo su <b>hash</b>
/// (SHA-256): así, aunque se filtre la base de datos, el token en claro no queda expuesto.
/// </summary>
public static class TokenCuenta
{
    /// <summary>Genera un token aleatorio seguro y apto para URL.</summary>
    public static string Nuevo() => TokenSeguro.Nuevo();

    /// <summary>Hash del token, que es lo único que se almacena.</summary>
    public static string Hash(string token) => TokenSeguro.Hash(token);
}
