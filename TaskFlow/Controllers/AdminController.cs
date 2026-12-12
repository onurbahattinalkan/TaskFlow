using TaskFlow.Helpers;     // RoleNotice için
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;        // YENİ: AppDbContext için
using TaskFlow.Models;
using TaskFlow.ViewModels;
using Microsoft.AspNetCore.SignalR;   // IHubContext için
using TaskFlow.Hubs;                  // NotificationHub için


namespace TaskFlow.Controllers;

// Sınıfın başındaki [Authorize]: bu controller'daki TÜM metotlar sadece Admin rolüne açık.
//  - Giriş yapmamış biri  → Login sayfasına
//  - Giriş yapmış ama Admin değil → AccessDenied sayfasına
// Yeni metot eklendiğinde ayrıca korumaya gerek yok, otomatik korunur.
[Authorize(Roles = AppRoles.Admin)]
public class AdminController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;

    // YENİ: ekip/proje/görev sayılarını almak için veritabanı bağlamı
        private readonly AppDbContext _context;

    // SignalR hub'ına controller'dan mesaj göndermek için (rolü değişen kişiyi anında yönlendirme)
    private readonly IHubContext<NotificationHub> _hub;

    // ASP.NET, Program.cs'te kayıtlı servisleri buraya otomatik verir
    public AdminController(UserManager<ApplicationUser> userManager, AppDbContext context,
                           IHubContext<NotificationHub> hub)
    {
        _userManager = userManager;
        _context = context;
        _hub = hub;
    }

    // ------------------------------------------------------------------
    // GET /Admin  → yönetici paneli ana sayfası (özet sayılar + kullanıcı listesi)
    // ------------------------------------------------------------------
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        // Geciken hesabı için "şu an". Veritabanında tarihler UTC olduğu için UtcNow.
        var now = DateTime.UtcNow;

        // 1) Özet sayılar: her satır veritabanına tek bir COUNT sorgusu gönderir
        var model = new AdminDashboardViewModel
        {
            UserCount = await _userManager.Users.CountAsync(),
            TeamCount = await _context.Teams.CountAsync(),
            ProjectCount = await _context.Projects.CountAsync(),
            TaskCount = await _context.Tasks.CountAsync(),

            // Bitmemiş (Done değil) ve son tarihi şu andan önce olan atamalar
            OverdueCount = await _context.TaskAssignments
                .CountAsync(a => a.Status != TaskItemStatus.Done && a.DueDate < now)
        };

        // 2) Her kullanıcının kaç ekipte olduğu: TeamMembers'ı UserId'ye göre grupla.
        //    Tek sorgu → sonuç sözlük: { "kullanıcıId": ekipSayısı, ... }
        var teamCounts = await _context.TeamMembers
            .GroupBy(tm => tm.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count);

        // 3) Kullanıcıları kullanıcı adına göre sıralı al
        var users = await _userManager.Users
            .OrderBy(u => u.UserName)
            .ToListAsync();

        // 4) Her kullanıcıyı tablo satırına çevir.
        //    Roller ayrı tabloda olduğu için kullanıcı başına GetRolesAsync çağrılıyor
        //    (birkaç düzine kullanıcı için sorun değil).
        foreach (var user in users)
        {
            model.Users.Add(new UserListItemViewModel
            {
                Id = user.Id,
                UserName = user.UserName ?? string.Empty,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                EmailConfirmed = user.EmailConfirmed,
                Roles = await _userManager.GetRolesAsync(user),

                // Sözlükte yoksa (hiç ekibi yoksa) 0
                TeamCount = teamCounts.GetValueOrDefault(user.Id)
            });
        }

        return View(model);
    }


    
    // ------------------------------------------------------------------
    // GET /Admin/Projects  → sistemdeki TÜM projeler (ekip üyeliğine bakmadan)
    // Not: /Projects artık "Projelerim"; Admin'e de sadece kendi ekiplerini gösteriyor.
    //      Bu yüzden burada _context.Projects doğrudan sorgulanıyor.
    // ------------------------------------------------------------------
    [HttpGet]
    public async Task<IActionResult> Projects()
    {
        var rows = await _context.Projects
            // Sadece okuyoruz: EF'in nesneleri takip etmesine gerek yok (daha hafif)
            .AsNoTracking()
            // Önce ada göre, aynı isimli projeler varsa Id'ye göre sırala
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            // Select: veritabanından sadece tabloda gereken alanlar gelir.
            // Count() gibi işlemler SQL'e çevrilir; görev/yorumlar belleğe yüklenmez.
            .Select(p => new AdminProjectRowViewModel
            {
                Id = p.Id,
                Name = p.Name,
                TeamId = p.TeamId,

                // TeamId zorunlu olduğu için ekip her zaman vardır (! uyarıyı susturur)
                TeamName = p.Team!.Name,

                // Projenin ekibindeki "Lider" rolündeki üyelerin kullanıcı adları
                LeaderNames = _context.TeamMembers
                    .Where(tm => tm.TeamId == p.TeamId && tm.TeamRole == TeamRoles.Leader)
                    .Select(tm => tm.User.UserName ?? string.Empty)
                    .ToList(),

                // Projenin görev sayısı
                TaskCount = p.Tasks.Count(),

                // Projenin tüm görevlerindeki yorumların toplamı
                CommentCount = p.Tasks.SelectMany(t => t.Comments).Count(),

                StartDate = p.StartDate,
                EndDate = p.EndDate
            })
            .ToListAsync();

        var model = new AdminProjectsViewModel
        {
            Projects = rows
        };

        return View(model);
    }

    
    // ------------------------------------------------------------------
    // POST /Admin/DeleteProject  → bir projeyi (ve ona bağlı her şeyi) siler
    // Form alanı: projectId (gizli input). İşlemden sonra Tüm Projeler sayfasına döner.
    // ------------------------------------------------------------------
    [HttpPost]
    [ValidateAntiForgeryToken]   // başka siteden sahte form gönderilmesin
    public async Task<IActionResult> DeleteProject(int projectId)
    {
        // 1) Projeyi TEK BAŞINA yükle (Include YOK!).
        //    Görev/kategori yüklenirse EF onları kendi sırasıyla tek tek siler;
        //    kategori görevden önce silinirse Task→Category (NoAction) kuralı hata verir.
        //    Sadece proje silinince gerisini PostgreSQL cascade ile aynı ifadede siler.
        var project = await _context.Projects.FirstOrDefaultAsync(p => p.Id == projectId);

        // 2) Proje yoksa (başka sekmede/başka Admin tarafından az önce silinmiş olabilir)
        if (project == null)
        {
            TempData["Error"] = "Proje bulunamadı; daha önce silinmiş olabilir.";
            return RedirectToAction(nameof(Projects));
        }

        // 3) Mesajda göstermek için SİLMEDEN ÖNCE say (sonra sayacak bir şey kalmaz)
        var taskCount = await _context.Tasks.CountAsync(t => t.ProjectId == projectId);
        var commentCount = await _context.Comments.CountAsync(c => c.TaskItem!.ProjectId == projectId);

        // 4) Sil. Cascade zinciri (veritabanında):
        //    Proje → Görevler + Kategoriler, Görevler → Atamalar + Yorumlar
        _context.Projects.Remove(project);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Veritabanı silmeyi reddederse uygulama çökmesin, mesaj gösterilsin
            TempData["Error"] = $"\"{project.Name}\" silinemedi: veritabanı hatası oluştu.";
            return RedirectToAction(nameof(Projects));
        }

        // 5) Başarılı: kaç görev/yorumun birlikte gittiğini de söyle
        TempData["Success"] = $"\"{project.Name}\" projesi silindi ({taskCount} görev, {commentCount} yorum ile birlikte).";
        return RedirectToAction(nameof(Projects));
    }


    // ------------------------------------------------------------------
    // GET /Admin/Roles  → kullanıcıların sistem rolünü değiştirme sayfası
    // ------------------------------------------------------------------
    [HttpGet]
    public async Task<IActionResult> Roles()
    {
        // Giriş yapan Admin'in Id'si: kendi satırını kilitlemek için
        var myId = _userManager.GetUserId(User);

        // Kullanıcıları kullanıcı adına göre sıralı al (Index'teki gibi)
        var users = await _userManager.Users
            .OrderBy(u => u.UserName)
            .ToListAsync();

        var model = new RoleManagementViewModel();

        foreach (var user in users)
        {
            // Roller ayrı tabloda; kullanıcı başına bir sorgu (az kullanıcı için sorun değil)
            var roles = await _userManager.GetRolesAsync(user);

            model.Users.Add(new UserRoleRowViewModel
            {
                Id = user.Id,
                UserName = user.UserName ?? string.Empty,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                CurrentRole = MainRole(roles),
                IsMe = user.Id == myId
            });
        }

        return View(model);
    }


    // ------------------------------------------------------------------
    // POST /Admin/ChangeRole  → bir kullanıcının sistem rolünü değiştirir
    // Form alanları: userId (gizli input), role (açılır liste)
    // ------------------------------------------------------------------
    [HttpPost]
    [ValidateAntiForgeryToken]   // başka siteden sahte form gönderilmesin
    public async Task<IActionResult> ChangeRole(string? userId, string? role)
    {
        // 1) Gelen veri geçerli mi? Rol sadece AppRoles.All içindekilerden biri olabilir.
        //    Normal kullanımda buraya düşülmez; F12 ile oynanmış istek → 400
        if (string.IsNullOrWhiteSpace(userId) || role == null || !AppRoles.All.Contains(role))
        {
            return BadRequest();
        }

        // 2) Admin kendi rolünü değiştiremez (sayfada form yok ama elle gönderilebilir)
        var myId = _userManager.GetUserId(User);
        if (userId == myId)
        {
            TempData["Error"] = "Kendi rolünü değiştiremezsin.";
            return RedirectToAction(nameof(Roles));
        }

        // 3) Kullanıcı var mı?
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return NotFound();
        }

        // Şu anki rolleri ve "ana rol" (Admin varsa Admin, yoksa User, yoksa boş)
        var currentRoles = await _userManager.GetRolesAsync(user);
        var oldRole = MainRole(currentRoles);

        // 4) Değişiklik yoksa veritabanına hiç dokunma
        if (oldRole == role)
        {
            TempData["Success"] = $"{user.UserName} zaten {role}; değişiklik yapılmadı.";
            return RedirectToAction(nameof(Roles));
        }

        // 5) Admin → User yapılıyorsa: bu kişi son Admin mi?
        if (oldRole == AppRoles.Admin)
        {
            var admins = await _userManager.GetUsersInRoleAsync(AppRoles.Admin);
            if (admins.Count <= 1)
            {
                TempData["Error"] = $"{user.UserName} sistemdeki son Admin; rolü değiştirilemez. Sistemde en az bir Admin kalmalı.";
                return RedirectToAction(nameof(Roles));
            }
        }

        // 6) Değiştir: eski rolleri çıkar, yenisini ekle.
        //    İkisi tek transaction içinde: biri hata verirse hiçbiri kaydedilmez (kullanıcı rolsüz kalmaz).
        await using var transaction = await _context.Database.BeginTransactionAsync();

        if (currentRoles.Count > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
            if (!removeResult.Succeeded)
            {
                // CommitAsync çağrılmadan çıkılırsa transaction otomatik geri alınır
                TempData["Error"] = "Eski rol kaldırılamadı: " +
                    string.Join(" ", removeResult.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Roles));
            }
        }

        var addResult = await _userManager.AddToRoleAsync(user, role);
        if (!addResult.Succeeded)
        {
            TempData["Error"] = "Yeni rol eklenemedi: " +
                string.Join(" ", addResult.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Roles));
        }

        // Rolü yoksa "Rol yok" yaz (ör. "test1: Rol yok → User")
        var oldText = string.IsNullOrEmpty(oldRole) ? "Rol yok" : oldRole;

        // Rolü değişen kişiye tek seferlik bildirim: AspNetUserTokens tablosuna yazılır.
        // Kişi bir sonraki açtığı sayfada görür, sonra silinir (RoleNoticeViewComponent).
        // Okunmamış eski bir mesaj varsa üzerine yazılır → en son değişiklik geçerli.
        // Transaction'ın içinde: mesaj kaydedilemezse rol değişikliği de geri alınır.
        var noticeResult = await _userManager.SetAuthenticationTokenAsync(
            user, RoleNotice.Provider, RoleNotice.Name,
            $"Rolün {oldText} → {role} olarak değiştirildi.");
        if (!noticeResult.Succeeded)
        {
            TempData["Error"] = "Bildirim kaydedilemediği için rol değiştirilmedi.";
            return RedirectToAction(nameof(Roles));
        }

        // Her şey yolunda: rol + bildirim birlikte kalıcı olsun
        await transaction.CommitAsync();

            // Kullanıcının sayfası açıksa: SignalR ile anında haber ver, tarayıcısı yeni rolünün ana sayfasına gitsin.
        // Orada 🔔 kutusu (RoleNotice) "Rolün ... değiştirildi" mesajını gösterecek.
        // Açık sayfası yoksa mesaj kimseye gitmez; kutu bir sonraki girişini bekler.
        var homeUrl = role == AppRoles.Admin
            ? Url.Action("Index", "Admin")   // "/Admin"
            : Url.Action("Index", "Home");   // "/"
        try
        {
            await _hub.Clients.User(user.Id).SendAsync("RoleChanged", homeUrl);
        }
        catch
        {
            // Rol zaten kaydedildi; anlık mesaj gitmezse de bildirim kutusu bir sonraki sayfada çıkar.
            // Bu yüzden burada hata göstermiyoruz.
        }

        TempData["Success"] = $"{user.UserName}: {oldText} → {role}";

        return RedirectToAction(nameof(Roles));
    }
    



    // Kullanıcının rol listesinden tek bir "ana rol" çıkarır.
    // Admin rolü varsa Admin sayılır (daha yetkili olan); yoksa User; hiçbiri yoksa boş metin.
    // 3. adımda ChangeRole metodu da bunu kullanacak.
    private static string MainRole(IList<string> roles)
    {
        if (roles.Contains(AppRoles.Admin)) return AppRoles.Admin;
        if (roles.Contains(AppRoles.User)) return AppRoles.User;
        return string.Empty;
    }




}