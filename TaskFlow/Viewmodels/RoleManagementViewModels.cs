namespace TaskFlow.ViewModels;

// /Admin/Roles sayfasındaki tek bir kullanıcı satırı
public class UserRoleRowViewModel
{
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    // Kullanıcının şu anki sistem rolü: "Admin", "User" ya da rolü yoksa boş metin
    public string CurrentRole { get; set; } = string.Empty;

    // Bu satır giriş yapan Admin'in kendisi mi? (Kendi rolünü değiştiremez, satırı kilitli gösterilir)
    public bool IsMe { get; set; }
}

// /Admin/Roles sayfasının tamamı
public class RoleManagementViewModel
{
    public List<UserRoleRowViewModel> Users { get; set; } = new();
}