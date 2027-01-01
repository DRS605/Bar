namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Decide si los documentos llevan la leyenda <b>«VERI*FACTU»</b> y el QR de cotejo. Solo deben llevarla
/// cuando los registros se remiten a la AEAT: si no, el cliente escanearía un QR que la sede no reconoce.
/// Comparte la sección <c>VeriFactu</c> con la remisión y exige lo mismo que ella (activa y con certificado).
/// </summary>
public sealed class OpcionesLeyendaVerifactu
{
    public const string Seccion = "VeriFactu";

    public bool Activo { get; set; }

    public string? CertificadoRuta { get; set; }

    /// <summary>¿Se imprime la leyenda y el QR?</summary>
    public bool Mostrar => Activo && !string.IsNullOrWhiteSpace(CertificadoRuta);
}
