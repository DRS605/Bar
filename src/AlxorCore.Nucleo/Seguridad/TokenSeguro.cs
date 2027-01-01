using System.Security.Cryptography;
using System.Text;

namespace AlxorCore.Nucleo.Seguridad;

/// <summary>
/// Secretos aleatorios que se entregan una sola vez (enlaces de cuenta, códigos de emparejado, claves de
/// dispositivo). Se guarda solo su <b>hash</b>: aunque se filtre la base de datos, no se pueden usar.
/// </summary>
public static class TokenSeguro
{
    /// <summary>Genera un secreto aleatorio apto para URL (32 bytes, base64url).</summary>
    public static string Nuevo()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>Hash (SHA-256, hex) del secreto, que es lo único que se almacena.</summary>
    public static string Hash(string? token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token ?? string.Empty)));
}
