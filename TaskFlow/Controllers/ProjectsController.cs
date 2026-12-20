using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.ViewModels;

namespace TaskFlow.Controllers;

// [Authorize]: giriş yapmamış kullanıcı bu controller'ın hiçbir sayfasına giremez → Login'e yönlenir
[Authorize]
public class ProjectsController : Controller
{
    // Veritabanı bağlantımız (Program.cs'te zaten kayıtlı, otomatik gelir)
    private readonly AppDbContext _context;

    // "Bu kişi bu ekipte ne yapabilir?" sorularının cevabı
    private readonly ITeamAuthorizationService _teamAuth;

    public ProjectsController(AppDbContext context, ITeamAuthorizationService teamAuth)
    {
        _context = context;
        _teamAuth = teamAuth;
    }

    // GET: /Projects?role=leader  →  Üstte proje kartları (rol sekmeleriyle), altta yeni proje formu
    // role: boş = Tümü, "leader" = Lideri olduğum, "member" = Üyesi olduğum
    public async Task<IActionResult> Index(string? role)
    {
        // Form boş bir projeyle başlar
        var model = await BuildIndexModelAsync(new Project(), ProjectRoleFilters.Parse(role));
        return View(model);
    }

    // GET: /Projects/Details/5  →  Projenin Genel Bakış (dashboard) sayfası
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
            return NotFound();

        // Projeyi ekibiyle birlikte bul
        var project = await _context.Projects
            .Include(p => p.Team)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (project == null)
            return NotFound();

        // Sadece ekip üyeleri (ve Admin) projeyi görebilir
        if (!await _teamAuth.IsMemberAsync(User, project.TeamId))
            return Forbid();

        // Yönetici mi? (Lider ya da Admin)
        var isManager = await _teamAuth.IsLeaderAsync(User, project.TeamId);

        // Giriş yapan kullanıcının Id'si (çerezdeki "NameIdentifier" bilgisi)
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Projenin TÜM atamaları, sadece gereken alanlarla (tek SQL sorgusu)
        var assignments = await _context.TaskAssignments
            .Where(a => a.TaskItem!.ProjectId == project.Id)
            .Select(a => new
            {
                a.UserId,
                a.Status,
                a.DueDate,
                Title = a.TaskItem!.Title
            })
            .ToListAsync();

        // Sadece bu kullanıcının atamaları
        var mine = assignments.Where(a => a.UserId == userId).ToList();

        var model = new ProjectDashboardViewModel
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            TeamName = project.Team?.Name ?? "",
            Description = project.Description,
            StartDate = project.StartDate,
            EndDate = project.EndDate,
            IsManager = isManager,
            TaskCount = await _context.Tasks.CountAsync(t => t.ProjectId == project.Id),
            MemberCount = await _context.TeamMembers.CountAsync(m => m.TeamId == project.TeamId),

            // İstatistikler: (Durum, Deadline) çiftlerinden hesaplanır
            ProjectStats = StatusStats.From(assignments.Select(a => (a.Status, a.DueDate))),
            MyStats = StatusStats.From(mine.Select(a => (a.Status, a.DueDate))),

            // Bitmemiş görevlerimden deadline'ı en yakın 5 tanesi
            MyUpcoming = mine
                .Where(a => a.Status != TaskItemStatus.Done)
                .OrderBy(a => a.DueDate)
                .Take(5)
                .Select(a => new UpcomingItem { Title = a.Title, DueDate = a.DueDate, Status = a.Status })
                .ToList()
        };

        // Ekip üyesi tablosu: SADECE yönetici görür
        if (isManager)
        {
            // Ekibin tüm üyeleri (hiç görevi olmayanlar da listede görünsün)
            var members = await _context.TeamMembers
                .Where(m => m.TeamId == project.TeamId)
                .Select(m => new { m.UserId, m.User.UserName, m.User.FullName })
                .ToListAsync();

            model.Members = members
                .Select(m => new MemberProgressRow
                {
                    UserName = m.UserName ?? "",
                    FullName = m.FullName,
                    Stats = StatusStats.From(assignments
                        .Where(a => a.UserId == m.UserId)
                        .Select(a => (a.Status, a.DueDate)))
                })
                .OrderByDescending(r => r.Stats.Total)   // en çok görevi olan üstte
                .ToList();
        }

        // Sol menü bilgisi (_ProjectLayout okur)
        ViewData["ProjectNav"] = new ProjectNavViewModel
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            TeamName = model.TeamName,
            IsManager = isManager,
            ActiveTab = ProjectTabs.Overview
        };

        return View(model);
    }

    // POST: /Projects/Create  →  Sayfanın altındaki formdan gelir
    // Prefix = "NewProject": formdaki alan adları "NewProject.Name" gibi olduğu için
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("Name,Description,StartDate,EndDate,TeamId", Prefix = "NewProject")] Project project)
    {
        // Tarih kuralı (hata anahtarı da "NewProject." ön ekiyle eklenmeli)
        ValidateDates(project, "NewProject.");

        // Seçilen ekip, kullanıcının lideri olduğu KENDİ ekiplerinden biri olmalı
        // (formdaki açılır listeyle aynı kural; Admin de kendi ekibi dışına proje açamaz).
        // Açılır listede zaten sadece bu ekipler var ama form elle değiştirilebilir.
        var myLeaderTeamIds = MyLeaderTeamIds(await _teamAuth.GetMyTeamRolesAsync(User));
        if (project.TeamId != 0 && !myLeaderTeamIds.Contains(project.TeamId))
        {
            ModelState.AddModelError("NewProject.TeamId",
                "Sadece lideri olduğunuz ekiplere proje ekleyebilirsiniz.");
        }

        // Hata varsa aynı sayfayı (kartlar + hatalı form) tekrar göster
        if (!ModelState.IsValid)
        {
            return View("Index", await BuildIndexModelAsync(project));
        }

        _context.Projects.Add(project);
        await _context.SaveChangesAsync();

        // Sayfa yenilenince üstte yeşil mesaj (_TempDataAlerts)
        TempData["Success"] = $"\"{project.Name}\" projesi oluşturuldu.";
        return RedirectToAction(nameof(Index));
    }

    // GET: /Projects/Edit/5  →  Formu mevcut bilgilerle dolu göster
    // GET: /Projects/Edit/5?returnUrl=/Admin/Projects  →  Kaydedince Tüm Projeler'e dön
    public async Task<IActionResult> Edit(int? id, string? returnUrl)
    {
        if (id == null)
            return NotFound();

        var project = await _context.Projects.FindAsync(id);
        if (project == null)
            return NotFound();

        // Sadece projenin ekibinin lideri (ya da Admin) düzenleyebilir.
        // Forbid() → AccessDenied sayfası
        if (!await _teamAuth.IsLeaderAsync(User, project.TeamId))
            return Forbid();

        await LoadLeaderTeamsAsync(project.TeamId);
        ViewBag.ReturnUrl = SafeReturnUrl(returnUrl);
        return View(project);
    }

    // POST: /Projects/Edit/5  →  Değişiklikleri kaydet
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id,
        [Bind("Id,Name,Description,StartDate,EndDate,TeamId")] Project project, string? returnUrl)
    {
        // Adresteki id ile formdaki gizli Id aynı olmalı
        if (id != project.Id)
            return NotFound();

        // Projenin veritabanındaki ŞU ANKİ ekibi (formdan gelen değişmiş olabilir).
        // Select ile sadece TeamId'yi çekiyoruz; int? sayesinde proje yoksa null gelir.
        var originalTeamId = await _context.Projects
            .Where(p => p.Id == id)
            .Select(p => (int?)p.TeamId)
            .FirstOrDefaultAsync();

        if (originalTeamId == null)
            return NotFound();

        // Mevcut ekibin lideri değilse düzenleyemez
        if (!await _teamAuth.IsLeaderAsync(User, originalTeamId.Value))
            return Forbid();

        // Proje başka bir ekibe taşınıyorsa o ekibin de lideri olmalı
        if (project.TeamId != originalTeamId && !await _teamAuth.IsLeaderAsync(User, project.TeamId))
        {
            ModelState.AddModelError(nameof(Project.TeamId),
                "Projeyi sadece lideri olduğunuz bir ekibe taşıyabilirsiniz.");
        }

        ValidateDates(project);

        if (!ModelState.IsValid)
        {
            await LoadLeaderTeamsAsync(project.TeamId);
            ViewBag.ReturnUrl = SafeReturnUrl(returnUrl);
            return View(project);
        }

        try
        {
            // Projeyi "değişti" olarak işaretle ve kaydet
            _context.Update(project);
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Biz düzenlerken proje başka biri tarafından silindiyse → 404
            if (!await _context.Projects.AnyAsync(p => p.Id == id))
                return NotFound();
            throw;
        }

        TempData["Success"] = "Proje güncellendi.";

        // Geldiği sayfaya dön (ör. Tüm Projeler); yoksa Projelerim
        var back = SafeReturnUrl(returnUrl);
        if (back != null)
            return LocalRedirect(back);

        return RedirectToAction(nameof(Index));
    }

    // GET: /Projects/Delete/5  →  Silme onay sayfası
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
            return NotFound();

        // Projeyi ekibiyle birlikte bul (onay sayfasında ekip adı görünsün)
        var project = await _context.Projects
            .Include(p => p.Team)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (project == null)
            return NotFound();

        if (!await _teamAuth.IsLeaderAsync(User, project.TeamId))
            return Forbid();

        // Bu projeye ait kaç görev var? (uyarı mesajı için)
        ViewBag.TaskCount = await _context.Tasks.CountAsync(t => t.ProjectId == id);

        return View(project);
    }

    // POST: /Projects/Delete/5  →  Projeyi gerçekten sil
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var project = await _context.Projects.FindAsync(id);

        if (project != null)
        {
            // POST'ta da yetki kontrolü (GET'i atlayıp doğrudan POST atılabilir)
            if (!await _teamAuth.IsLeaderAsync(User, project.TeamId))
                return Forbid();

            // Görevler, atamalar, yorumlar ve kategoriler veritabanında kademeli silinir
            _context.Projects.Remove(project);
            await _context.SaveChangesAsync();
            TempData["Success"] = $"\"{project.Name}\" projesi silindi.";
        }

        return RedirectToAction(nameof(Index));
    }


    // ---------- Yardımcı metotlar ----------

    // Projelerim sayfasının modelini hazırlar (Index GET ve hatalı Create POST kullanır).
    // Herkes (Admin dahil) SADECE üyesi olduğu ekiplerin projelerini görür.
    // Bütün projelerin listesi yönetici panelinde (Admin → Tüm Projeler).
    // roleFilter: seçili rol sekmesi (hatalı Create sonrası Tümü)
    private async Task<ProjectsIndexViewModel> BuildIndexModelAsync(
        Project newProject, ProjectRoleFilter roleFilter = ProjectRoleFilter.All)
    {
        var isAdmin = User.IsInRole(AppRoles.Admin);

        // Kullanıcının kendi ekipleri ve o ekipteki rolü: { ekipId: "Lider"/"Üye" }
        var myRoles = await _teamAuth.GetMyTeamRolesAsync(User);

        // Kartlar için ekip Id'leri (List: EF bunu SQL'de "TeamId IN (...)" yapar)
        var myTeamIds = myRoles.Keys.ToList();

        // Lideri olduğu kendi ekipleri (yeni proje formunun listesi)
        var myLeaderTeamIds = MyLeaderTeamIds(myRoles);

        // Kart verileri. Select ile sadece gereken alanları çekiyoruz;
        // sayılar (Count) SQL tarafında hesaplanır, görevler belleğe yüklenmez.
        var cards = await _context.Projects
            .Where(p => myTeamIds.Contains(p.TeamId))
            .OrderBy(p => p.Name)
            .Select(p => new ProjectCardViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                TeamId = p.TeamId,
                TeamName = p.Team!.Name,
                StartDate = p.StartDate,
                EndDate = p.EndDate,
                TaskCount = p.Tasks.Count(),
                AssignmentCount = p.Tasks.SelectMany(t => t.Assignments).Count(),
                DoneCount = p.Tasks.SelectMany(t => t.Assignments)
                                   .Count(a => a.Status == TaskItemStatus.Done)
            })
            .ToListAsync();

        // Her kart için: kullanıcının o ekipteki rolü ve "düzenle/sil butonları görünsün mü?"
        foreach (var card in cards)
        {
            card.MyRole = myRoles[card.TeamId];
            // Admin kendi ekibinde Üye olsa bile yönetebilir (diğer sayfalardaki kural aynı)
            card.CanManage = isAdmin || card.MyRole == TeamRoles.Leader;
        }

        // Sekme sayıları filtreden ÖNCE hesaplanır (hangi sekme seçili olursa olsun hepsi görünsün)
        var counts = ProjectRoleFilters.All.ToDictionary(
            f => f,
            f => cards.Count(c => ProjectRoleFilters.Matches(c, f)));

        var totalCount = cards.Count;

        // Seçili sekmeye uymayan kartları çıkar (kartlar zaten bellekte, yeni sorgu yok)
        cards = cards.Where(c => ProjectRoleFilters.Matches(c, roleFilter)).ToList();

        // Formdaki ekip listesi: sadece lideri olunan KENDİ ekipleri.
        // (Admin de burada sadece kendi ekiplerini görür; böylece açtığı proje listesinde de çıkar.)
        var leaderTeams = await _context.Teams
            .Where(t => myLeaderTeamIds.Contains(t.Id))
            .OrderBy(t => t.Name)
            .ToListAsync();

        return new ProjectsIndexViewModel
        {
            Projects = cards,
            NewProject = newProject,
            IsAdmin = isAdmin,
            Role = roleFilter,
            Counts = counts,
            TotalCount = totalCount,
            // TeamId 0 ise (henüz seçilmemiş) hiçbir ekip seçili gelmesin
            LeaderTeams = new SelectList(leaderTeams, "Id", "Name",
                newProject.TeamId == 0 ? null : newProject.TeamId)
        };
    }

    // returnUrl sadece KENDİ sitemizin adresi olabilir (dış siteye yönlendirme / open redirect saldırısına karşı).
    // Geçerliyse aynısını, değilse null döner.
    private string? SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;

    // Rol sözlüğünden lideri olunan ekiplerin Id'lerini çıkarır
    private static List<int> MyLeaderTeamIds(Dictionary<int, string> myRoles) =>
        myRoles.Where(r => r.Value == TeamRoles.Leader).Select(r => r.Key).ToList();

    // Bitiş tarihi başlangıçtan önce olamaz.
    // prefix: Index formunda alanlar "NewProject.EndDate" olduğu için hata anahtarı da öyle olmalı
    private void ValidateDates(Project project, string prefix = "")
    {
        if (project.StartDate.HasValue && project.EndDate.HasValue
            && project.EndDate < project.StartDate)
        {
            ModelState.AddModelError(prefix + nameof(Project.EndDate),
                "Bitiş tarihi başlangıç tarihinden önce olamaz.");
        }
    }

    // Edit sayfasındaki ekip açılır listesi: sadece lideri olunan ekipler.
    // Burada Admin için TÜM ekipler gelir (Projelerim'den farklı): Admin yönetici panelinden
    // başka bir ekibin projesini düzenlerken projenin şu anki ekibi de listede olmalı.
    private async Task LoadLeaderTeamsAsync(int? selectedTeamId = null)
    {
        var leaderTeamIds = await _teamAuth.GetLeaderTeamIdsAsync(User);

        ViewBag.Teams = new SelectList(
            await _context.Teams
                .Where(t => leaderTeamIds.Contains(t.Id))
                .OrderBy(t => t.Name)
                .ToListAsync(),
            "Id", "Name", selectedTeamId);
    }
}