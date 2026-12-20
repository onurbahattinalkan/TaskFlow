using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Dtos;
using TaskFlow.Helpers;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.Controllers.Api;

/// <summary>
/// Görevler için REST API (CRUD). Giriş yapılmış olmalı (tarayıcıdaki giriş çerezi kullanılır).
/// </summary>
// [ApiController]: JSON → DTO çevirisi, otomatik 400 (doğrulama), standart hata gövdesi
// [Route]: tüm uç noktalar /api/tasks altında
// [Authorize]: giriş zorunlu (girişsiz istek 401 alır, Login'e yönlenmez)
// [Tags]: Swagger'da bu uç noktaların başlığı
// [Produces]: cevaplar JSON
// [ProducesResponseType] (sınıf seviyesi): her uç nokta için geçerli olası kodlar
[ApiController]
[Route("api/tasks")]
[Authorize]
[Tags("Görevler")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class TasksApiController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ITeamAuthorizationService _teamAuth;

    public TasksApiController(AppDbContext context, ITeamAuthorizationService teamAuth)
    {
        _context = context;
        _teamAuth = teamAuth;
    }

    /// <summary>Projenin görevlerini listeler.</summary>
    /// <remarks>
    /// Lider/Admin: projedeki tüm görevler ve tüm atamalar.
    /// Normal üye: sadece kendisine atanan görevler ve sadece kendi ataması.
    /// </remarks>
    /// <param name="projectId">Projenin Id'si.</param>
    /// <response code="200">Görev listesi.</response>
    /// <response code="403">Kullanıcı projenin ekibinde değil.</response>
    /// <response code="404">Proje bulunamadı.</response>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<TaskDto>>> GetTasks([FromQuery] int projectId)
    {
        // Proje var mı? (sadece ekip Id'si lazım, tüm satırı çekmeye gerek yok)
        var teamId = await _context.Projects
            .Where(p => p.Id == projectId)
            .Select(p => (int?)p.TeamId)   // (int?): proje yoksa 0 değil null gelsin
            .FirstOrDefaultAsync();

        if (teamId == null)
            return NotFound();   // 404

        // Ekipte değilse göremez
        if (!await _teamAuth.IsMemberAsync(User, teamId.Value))
            return Forbid();     // 403

        var isManager = await _teamAuth.IsLeaderAsync(User, teamId.Value);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var query = _context.Tasks.Where(t => t.ProjectId == projectId);

        // Normal üye: sadece en az bir ataması kendisine ait olan görevler
        if (!isManager)
            query = query.Where(t => t.Assignments.Any(a => a.UserId == userId));

        var tasks = await ToDto(query.OrderBy(t => t.CreatedAt), isManager, userId)
            .ToListAsync();

        return tasks;   // 200 + JSON dizi
    }

    /// <summary>Tek bir görevi getirir.</summary>
    /// <param name="id">Görevin Id'si.</param>
    /// <response code="200">Görev.</response>
    /// <response code="403">Kullanıcı projenin ekibinde değil.</response>
    /// <response code="404">Görev bulunamadı (ya da normal üyeye atanmamış).</response>
    // {id:int}: sadece sayı kabul edilir (/api/tasks/abc → 404)
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TaskDto>> GetTask(int id)
    {
        // Görevin projesinin ekibi
        var teamId = await _context.Tasks
            .Where(t => t.Id == id)
            .Select(t => (int?)t.Project!.TeamId)
            .FirstOrDefaultAsync();

        if (teamId == null)
            return NotFound();

        if (!await _teamAuth.IsMemberAsync(User, teamId.Value))
            return Forbid();

        var isManager = await _teamAuth.IsLeaderAsync(User, teamId.Value);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var query = _context.Tasks.Where(t => t.Id == id);

        if (!isManager)
            query = query.Where(t => t.Assignments.Any(a => a.UserId == userId));

        var task = await ToDto(query, isManager, userId).FirstOrDefaultAsync();

        // Üye ama bu görev ona atanmamış → onun açısından böyle bir görev yok
        if (task == null)
            return NotFound();

        return task;   // 200 + JSON nesne
    }

    /// <summary>Yeni görev oluşturur ve seçilen kişilere atar (sadece Lider/Admin).</summary>
    /// <remarks>
    /// Kategori için ya categoryId (mevcut) ya da newCategoryName (yeni) gönderilir.
    /// Son tarihler saat dilimiyle gönderilir, örn: 2026-11-30T18:00:00+03:00
    /// </remarks>
    /// <response code="201">Görev oluşturuldu; Location başlığında adresi var.</response>
    /// <response code="400">Doğrulama hatası (errors alanında ayrıntılar).</response>
    /// <response code="403">Kullanıcı bu projenin yöneticisi değil.</response>
    /// <response code="404">Proje bulunamadı.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TaskDto>> CreateTask(TaskCreateDto dto)
    {
        // Buraya gelindiyse DTO kuralları ([Required] vb.) zaten geçti; bozuksa otomatik 400 dönerdi

        var project = await _context.Projects.FirstOrDefaultAsync(p => p.Id == dto.ProjectId);
        if (project == null)
            return NotFound();   // 404

        // Görev oluşturmak yöneticiye özel
        if (!await _teamAuth.IsLeaderAsync(User, project.TeamId))
            return Forbid();     // 403

        // Veritabanı gerektiren kontroller (hatalar ModelState'e eklenir)
        var category = await ResolveCategoryAsync(project.Id, dto);
        await ValidateAssigneesAsync(project.TeamId, dto.Assignees);

        // Hata varsa otomatik 400 ile AYNI biçimde cevap ver
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var nowUtc = DateTime.UtcNow;

        var task = new TaskItem
        {
            Title = dto.Title.Trim(),
            Description = dto.Description,
            ProjectId = project.Id,
            Category = category!,   // yeni kategoriyse EF onu da ekler
            CreatedAt = nowUtc
        };

        // Gönderilen her kişi için bir atama
        foreach (var a in dto.Assignees)
        {
            task.Assignments.Add(new TaskAssignment
            {
                UserId = a.UserId,
                // DateTimeOffset → UTC (hangi saat diliminden gelirse gelsin doğru çevrilir)
                DueDate = a.DueDate!.Value.UtcDateTime,
                Status = TaskItemStatus.Todo,
                AssignedAt = nowUtc
            });
        }

        _context.Tasks.Add(task);
        await _context.SaveChangesAsync();

        // Kaydedilen görevi kullanıcı adları ve kategoriyle birlikte DTO olarak geri oku
        var result = await ToDto(_context.Tasks.Where(t => t.Id == task.Id), isManager: true, userId: null)
            .FirstAsync();

        // 201 Created + Location: /api/tasks/{id} + gövdede yeni görev
        return CreatedAtAction(nameof(GetTask), new { id = task.Id }, result);
    }

    /// <summary>Görevi düzenler (sadece Lider/Admin).</summary>
    /// <remarks>
    /// assignees listesi atamaların SON HALİDİR: listede olmayan mevcut atamalar silinir,
    /// yeni kişiler eklenir, kalanların son tarihi güncellenir (durumları korunur).
    /// </remarks>
    /// <param name="id">Görevin Id'si.</param>
    /// <param name="dto">Görevin yeni hali.</param>
    /// <response code="204">Güncellendi.</response>
    /// <response code="400">Doğrulama hatası.</response>
    /// <response code="403">Kullanıcı bu projenin yöneticisi değil.</response>
    /// <response code="404">Görev bulunamadı.</response>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateTask(int id, TaskUpdateDto dto)
    {
        // Görevi projesi ve atamalarıyla birlikte yükle (değiştireceğimiz için Select değil Include)
        var task = await _context.Tasks
            .Include(t => t.Project)
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (task == null)
            return NotFound();   // 404

        // Proje gövdeden değil görevin kendisinden alınır
        var project = task.Project!;

        if (!await _teamAuth.IsLeaderAsync(User, project.TeamId))
            return Forbid();     // 403

        // Mevcut son tarihler: değiştirilmeyenler "geçmiş zaman" kontrolüne takılmasın
        var existingDue = task.Assignments.ToDictionary(a => a.UserId, a => a.DueDate);

        var category = await ResolveCategoryAsync(project.Id, dto);
        await ValidateAssigneesAsync(project.TeamId, dto.Assignees, existingDue);

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);   // 400

        var nowUtc = DateTime.UtcNow;

        // ---------- Ortak bilgiler ----------
        task.Title = dto.Title.Trim();
        task.Description = dto.Description;
        task.Category = category!;

        // ---------- Atamalar ----------
        var newIds = dto.Assignees.Select(a => a.UserId).ToHashSet();

        // 1) Listede olmayan kişilerin atamalarını sil
        foreach (var old in task.Assignments.Where(a => !newIds.Contains(a.UserId)).ToList())
        {
            _context.TaskAssignments.Remove(old);
        }

        // 2) Listedeki kişiler: yeni ise ekle, varsa son tarihini güncelle
        foreach (var a in dto.Assignees)
        {
            var dueUtc = a.DueDate!.Value.UtcDateTime;
            var existing = task.Assignments.FirstOrDefault(x => x.UserId == a.UserId);

            if (existing == null)
            {
                task.Assignments.Add(new TaskAssignment
                {
                    UserId = a.UserId,
                    DueDate = dueUtc,
                    Status = TaskItemStatus.Todo,
                    AssignedAt = nowUtc
                });
            }
            else if (Math.Abs((existing.DueDate - dueUtc).TotalMinutes) >= 1)
            {
                // Sadece gerçekten değiştiyse (saniye farklarını yok say)
                existing.DueDate = dueUtc;
            }
            // Status ve AssignedAt korunur
        }

        await _context.SaveChangesAsync();

        return NoContent();   // 204: başarılı, gövde yok
    }

    /// <summary>Görevi tamamen siler (sadece Lider/Admin).</summary>
    /// <remarks>
    /// Atamaları ve yorumları da silinir. Görevi sadece bir kişiden kaldırmak için
    /// PUT ile o kişiyi assignees listesinden çıkarın.
    /// </remarks>
    /// <param name="id">Görevin Id'si.</param>
    /// <response code="204">Silindi.</response>
    /// <response code="403">Kullanıcı bu projenin yöneticisi değil.</response>
    /// <response code="404">Görev bulunamadı.</response>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTask(int id)
    {
        // Yetki kontrolü için projesiyle birlikte yükle
        var task = await _context.Tasks
            .Include(t => t.Project)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (task == null)
            return NotFound();   // 404

        if (!await _teamAuth.IsLeaderAsync(User, task.Project!.TeamId))
            return Forbid();     // 403

        _context.Tasks.Remove(task);
        await _context.SaveChangesAsync();

        return NoContent();   // 204
    }

    // ---------- Yardımcı metotlar ----------

    // TaskItem sorgusunu TaskDto'ya çevirir (EF bunu tek bir SQL sorgusuna dönüştürür).
    // isManager false ise atamalardan sadece giriş yapan kişininki gelir.
    private static IQueryable<TaskDto> ToDto(IQueryable<TaskItem> tasks, bool isManager, string? userId) =>
        tasks.Select(t => new TaskDto
        {
            Id = t.Id,
            Title = t.Title,
            Description = t.Description,
            ProjectId = t.ProjectId,
            CreatedAt = t.CreatedAt,
            Category = new CategoryDto
            {
                Id = t.Category!.Id,
                Name = t.Category.Name,
                Color = t.Category.Color
            },
            Assignments = t.Assignments
                .Where(a => isManager || a.UserId == userId)
                .OrderBy(a => a.DueDate)
                .Select(a => new AssignmentDto
                {
                    Id = a.Id,
                    UserId = a.UserId,
                    UserName = a.User!.UserName ?? "",
                    FullName = a.User.FullName,
                    DueDate = a.DueDate,
                    Status = a.Status,
                    AssignedAt = a.AssignedAt
                })
                .ToList()
        });

    // Kategoriyi belirler: yeni ad yazıldıysa onu bulur/oluşturur, yoksa seçilen Id'yi doğrular.
    // Bulamazsa ModelState'e hata ekler ve null döner. (POST ve PUT ortak kullanır)
    private async Task<Category?> ResolveCategoryAsync(int projectId, TaskUpdateDto dto)
    {
        var newName = dto.NewCategoryName?.Trim();

        if (!string.IsNullOrEmpty(newName))
        {
            // Aynı isim projede zaten varsa onu kullan (büyük/küçük harf duyarsız)
            // ILIKE: karşılaştırmanın İKİ tarafı da PostgreSQL'de yapılır. Eskiden sağ taraf C#'ta ToLower()
            // ile küçültülüyordu; Türkçe Windows'ta "UI".ToLower() = "uı" olduğu için aynı ad kaçıyordu.
            var existing = await _context.Categories.FirstOrDefaultAsync(c =>
                c.ProjectId == projectId && EF.Functions.ILike(c.Name, SearchHelper.EscapeLike(newName)));

            if (existing != null)
                return existing;

            // Renk paletten değilse varsayılan renk
            var color = dto.NewCategoryColor?.Trim().ToLowerInvariant();
            if (color == null || !CategoryColors.All.ContainsKey(color))
                color = CategoryColors.Default;

            return new Category { Name = newName, Color = color, ProjectId = projectId };
        }

        if (dto.CategoryId.HasValue)
        {
            // Seçilen kategori bu projeye mi ait?
            var category = await _context.Categories.FirstOrDefaultAsync(c =>
                c.Id == dto.CategoryId && c.ProjectId == projectId);

            if (category != null)
                return category;

            ModelState.AddModelError(nameof(dto.CategoryId), "Kategori bu projede bulunamadı.");
            return null;
        }

        ModelState.AddModelError(nameof(dto.CategoryId), "CategoryId ya da NewCategoryName gönderilmelidir.");
        return null;
    }

    // Atanan kişileri kontrol eder; hataları ModelState'e ekler. (POST ve PUT ortak kullanır)
    // existingDue: düzenlemede kişilerin mevcut son tarihleri (UTC); oluşturmada null
    private async Task ValidateAssigneesAsync(
        int teamId, List<AssigneeDto> assignees, Dictionary<string, DateTime>? existingDue = null)
    {
        // Ekip üyelerinin Id'leri (HashSet: Contains hızlı çalışır)
        var memberIds = (await _context.TeamMembers
            .Where(m => m.TeamId == teamId)
            .Select(m => m.UserId)
            .ToListAsync()).ToHashSet();

        var seen = new HashSet<string>();   // aynı kişi iki kez gönderilmesin
        var nowUtc = DateTime.UtcNow;

        for (int i = 0; i < assignees.Count; i++)
        {
            var a = assignees[i];
            // Hata anahtarı otomatik 400'deki gibi: "Assignees[0].UserId"
            var key = $"{nameof(TaskUpdateDto.Assignees)}[{i}]";

            if (!seen.Add(a.UserId))
            {
                ModelState.AddModelError($"{key}.{nameof(AssigneeDto.UserId)}", "Aynı kişi birden fazla kez gönderildi.");
                continue;
            }

            if (!memberIds.Contains(a.UserId))
            {
                ModelState.AddModelError($"{key}.{nameof(AssigneeDto.UserId)}", "Bu kişi projenin ekibinde değil.");
                continue;
            }

            var dueUtc = a.DueDate!.Value.UtcDateTime;

            // Düzenlemede bu kişinin son tarihi DEĞİŞMEDİYSE geçmişte olması sorun değil
            var unchanged = existingDue != null
                && existingDue.TryGetValue(a.UserId, out var oldDue)
                && Math.Abs((oldDue - dueUtc).TotalMinutes) < 1;

            if (!unchanged && dueUtc <= nowUtc)
                ModelState.AddModelError($"{key}.{nameof(AssigneeDto.DueDate)}", "Son tarih geçmiş bir zaman olamaz.");
        }
    }
}