using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class Week8_TeamMemberUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Benzersiz index'ten ÖNCE: aynı ekipte aynı kişiye ait çift satırları temizle.
            // Çift satır varsa CreateIndex hata verir. Kalan satır: Lider olan; ikisi de aynıysa en eski (küçük Id).
            // Zeynep'in veritabanında da aynı migration çalışacağı için temizlik burada yapılıyor.
            migrationBuilder.Sql(@"
                DELETE FROM ""TeamMembers"" a
                USING ""TeamMembers"" b
                WHERE a.""TeamId"" = b.""TeamId""
                  AND a.""UserId"" = b.""UserId""
                  AND (CASE WHEN a.""TeamRole"" = 'Lider' THEN 0 ELSE 1 END, a.""Id"")
                    > (CASE WHEN b.""TeamRole"" = 'Lider' THEN 0 ELSE 1 END, b.""Id"");");
            migrationBuilder.DropIndex(
                name: "IX_TeamMembers_TeamId",
                table: "TeamMembers");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMembers_TeamId_UserId",
                table: "TeamMembers",
                columns: new[] { "TeamId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeamMembers_TeamId_UserId",
                table: "TeamMembers");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMembers_TeamId",
                table: "TeamMembers",
                column: "TeamId");
        }
    }
}
