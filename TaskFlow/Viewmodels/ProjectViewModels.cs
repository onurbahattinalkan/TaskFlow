using Microsoft.AspNetCore.Mvc.Rendering;
using TaskFlow.Models;

namespace TaskFlow.ViewModels;

// Projeler sayfasındaki TEK bir kartın verisi.
// Veritabanından sadece kartta gösterilecek alanları çekiyoruz (tüm görevleri yüklemeden).
public class ProjectCardViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    // Projedeki görev sayısı
    public int TaskCount { get; set; }

    // Toplam atama sayısı ve bunlardan "Tamamlandı" olanlar
    public int AssignmentCount { get; set; }
    public int DoneCount { get; set; }

    // Kullanıcının bu projenin ekibindeki rolü: "Lider" ya da "Üye" (kartta rozet olarak görünür)
    public string MyRole { get; set; } = string.Empty;

    // Bu kullanıcı projeyi düzenleyip silebilir mi? (ekip lideri ya da Admin)
    public bool CanManage { get; set; }

    // Tamamlanma yüzdesi: atama yoksa 0, varsa biten / toplam
    public int CompletionPercent =>
        AssignmentCount == 0 ? 0 : (int)Math.Round(100.0 * DoneCount / AssignmentCount);
}

// Projeler sayfasının tamamı: üstte kartlar, altta yeni proje formu
public class ProjectsIndexViewModel
{
    public List<ProjectCardViewModel> Projects { get; set; } = new();

    // Alttaki formun bağlandığı boş (ya da hatalı gönderilmiş) proje
    public Project NewProject { get; set; } = new();

    // Formdaki "Ekip" açılır listesi: sadece lideri olunan ekipler
    public SelectList LeaderTeams { get; set; } = new SelectList(Array.Empty<Team>());

    // Giriş yapan kişi Admin mi? (Admin'e "diğer ekiplerin projeleri yönetici panelinde" notu çıkar)
    public bool IsAdmin { get; set; }

    // Seçili rol sekmesi (Tümü / Lideri olduğum / Üyesi olduğum)
    public ProjectRoleFilter Role { get; set; } = ProjectRoleFilter.All;

    // Her sekmenin yanındaki proje sayısı
    public Dictionary<ProjectRoleFilter, int> Counts { get; set; } = new();

    // Filtreden ÖNCE kullanıcının toplam proje sayısı
    // (0 ise "henüz proje yok" mesajı, değilse sekmeler çıkar)
    public int TotalCount { get; set; }

    // Hiçbir ekibin lideri değilse form gösterilmez
    public bool CanCreate => LeaderTeams.Any();
}

// Projelerim sayfasındaki rol sekmeleri. Adreste ?role=leader / ?role=member olarak görünür.
public enum ProjectRoleFilter
{
    All,      // Tümü
    Leader,   // Lideri olduğum ekiplerin projeleri
    Member    // Sadece üyesi olduğum ekiplerin projeleri
}

// Rol sekmeleriyle ilgili küçük yardımcılar (görev listesindeki TaskListFilter'a benzer)
public static class ProjectRoleFilters
{
    // Sekmelerin sırası
    public static readonly ProjectRoleFilter[] All =
    {
        ProjectRoleFilter.All,
        ProjectRoleFilter.Leader,
        ProjectRoleFilter.Member
    };

    // Adres çubuğundan gelen yazıyı filtreye çevirir. Tanınmayan değer → Tümü (hata sayfası çıkmaz).
    // "leader", "Leader" ve "1" kabul edilir; "7" ya da "abc" Tümü olur.
    public static ProjectRoleFilter Parse(string? value) =>
        Enum.TryParse<ProjectRoleFilter>(value, ignoreCase: true, out var r) && Enum.IsDefined(r)
            ? r
            : ProjectRoleFilter.All;

    // Sekme yazısı
    public static string Text(ProjectRoleFilter f) => f switch
    {
        ProjectRoleFilter.Leader => "👑 Lideri olduğum",
        ProjectRoleFilter.Member => "Üyesi olduğum",
        _ => "Tümü"
    };

    // Sayı rozetinin rengi (Bootstrap sınıfı)
    public static string BadgeCss(ProjectRoleFilter f) =>
        f == ProjectRoleFilter.Leader ? "text-bg-warning" : "text-bg-secondary";

    // Bir proje kartı bu sekmeye uyuyor mu?
    public static bool Matches(ProjectCardViewModel card, ProjectRoleFilter f) => f switch
    {
        ProjectRoleFilter.Leader => card.MyRole == TeamRoles.Leader,
        ProjectRoleFilter.Member => card.MyRole != TeamRoles.Leader,
        _ => true
    };
}
