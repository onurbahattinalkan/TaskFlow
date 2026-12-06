namespace TaskFlow.Models;

// Sistem rollerinin adları. Kodun her yerinde "Admin" yazmak yerine AppRoles.Admin kullanıyoruz:
// yazım hatası yapılırsa derleyici yakalar, rol adı değişirse tek yerden değişir.
public static class AppRoles
{
    public const string Admin = "Admin"; // site yöneticisi: tüm kullanıcıları/ekipleri görür
    public const string User = "User";   // kayıt olan herkes

    // Tüm roller, açılır listede görünecek sırayla.
    // Rol sayfasındaki <select> buradan doldurulur; ChangeRole da gelen rolün bu listede olup olmadığına bakacak.
    public static readonly string[] All = { Admin, User };

}