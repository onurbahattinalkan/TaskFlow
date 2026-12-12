using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.ViewComponents;

// Proje içi sayfaların (_ProjectLayout) üstünde çalışan küçük parça.
// Admin, ekibinde OLMADIĞI bir projeyi açtıysa (ör. yönetici panelinden ya da adresi yazarak)
// "Bu proje senin değil, Yönetici olarak görüntülüyorsun" uyarısını gösterir.
// Normal kullanıcılar zaten sadece kendi projelerini açabildiği için onlara hiçbir şey çizilmez.
// Adı "ProjectAccessNotice": Component.InvokeAsync("ProjectAccessNotice", new { projectId }) ile çağrılır.
public class ProjectAccessNoticeViewComponent : ViewComponent
{
    private readonly AppDbContext _context;
    private readonly ITeamAuthorizationService _teamAuth;

    public ProjectAccessNoticeViewComponent(AppDbContext context, ITeamAuthorizationService teamAuth)
    {
        _context = context;
        _teamAuth = teamAuth;
    }

    public async Task<IViewComponentResult> InvokeAsync(int projectId)
    {
        // Admin değilse: uyarı gerekmez, veritabanına da gitme
        // (Admin olmayan biri ekip dışı projeye zaten giremez, controller Forbid döner)
        if (!UserClaimsPrincipal.IsInRole(AppRoles.Admin))
        {
            return Content(string.Empty);
        }

        // Projenin ekibi (sadece TeamId; (int?): proje yoksa 0 değil null gelsin)
        var teamId = await _context.Projects
            .Where(p => p.Id == projectId)
            .Select(p => (int?)p.TeamId)
            .FirstOrDefaultAsync();

        // Proje yoksa ya da Admin bu ekibin gerçek üyesiyse uyarı yok
        if (teamId == null || await _teamAuth.IsOwnTeamAsync(UserClaimsPrincipal, teamId.Value))
        {
            return Content(string.Empty);
        }

        // Views/Shared/Components/ProjectAccessNotice/Default.cshtml
        return View("Default");
    }
}
