using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DispositivosEmparejados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispositivo",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    codigo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    codigo_expira = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    clave_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    emparejado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_uso_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dispositivo", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dispositivo_empresa",
                schema: "organizacion",
                table: "dispositivo",
                column: "empresa_id");

            migrationBuilder.CreateIndex(
                name: "ux_dispositivo_clave",
                schema: "organizacion",
                table: "dispositivo",
                column: "clave_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_dispositivo_codigo",
                schema: "organizacion",
                table: "dispositivo",
                column: "codigo_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dispositivo",
                schema: "organizacion");
        }
    }
}
