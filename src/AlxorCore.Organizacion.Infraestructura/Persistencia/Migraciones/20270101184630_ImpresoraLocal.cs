using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ImpresoraLocal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "impresora",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    direccion = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    puerto = table.Column<int>(type: "integer", nullable: false),
                    abrir_cajon = table.Column<bool>(type: "boolean", nullable: false),
                    imprimir_al_cobrar = table.Column<bool>(type: "boolean", nullable: false),
                    imprimir_comandas = table.Column<bool>(type: "boolean", nullable: false),
                    actualizada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_impresora", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_impresora_empresa",
                schema: "organizacion",
                table: "impresora",
                column: "empresa_id",
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("organizacion", "impresora"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "impresora",
                schema: "organizacion");
        }
    }
}
