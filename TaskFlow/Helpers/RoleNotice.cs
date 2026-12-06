namespace TaskFlow.Helpers;

// Rolü değişen kullanıcıya gösterilecek tek seferlik mesajın AspNetUserTokens tablosundaki adı.
// Tablodaki her satır: UserId + LoginProvider + Name → Value (mesaj metni).
// Yazan (AdminController) ve okuyan (RoleNoticeViewComponent) aynı adları buradan kullanır.
public static class RoleNotice
{
    public const string Provider = "TaskFlow";
    public const string Name = "RoleChangeNotice";
}