using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Services;

public class TeamAuthorizationService : ITeamAuthorizationService
{
    private readonly AppDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public TeamAuthorizationService(AppDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<bool> IsMemberAsync(ClaimsPrincipal user, int teamId)
    {
        // Admin her ekibe erişebilir (çerezdeki rol bilgisi, veritabanına gitmeden)
        if (user.IsInRole(AppRoles.Admin))
            return true;

        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return false; // giriş yapılmamış

        // AnyAsync: "en az bir satır var mı?" → SQL'de EXISTS; satırları çekmez, hızlıdır
        return await _context.TeamMembers
            .AnyAsync(m => m.TeamId == teamId && m.UserId == userId);
    }

    public async Task<bool> IsLeaderAsync(ClaimsPrincipal user, int teamId)
    {
        if (user.IsInRole(AppRoles.Admin))
            return true;

        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return false;

        // Üyelik + rolün Lider olması
        return await _context.TeamMembers
            .AnyAsync(m => m.TeamId == teamId
                        && m.UserId == userId
                        && m.TeamRole == TeamRoles.Leader);
    }

    public async Task<List<int>> GetMemberTeamIdsAsync(ClaimsPrincipal user)
    {
        // Admin: tüm ekipler
        if (user.IsInRole(AppRoles.Admin))
            return await _context.Teams.Select(t => t.Id).ToListAsync();

        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return new List<int>();

        // Kullanıcının üyelik satırlarındaki ekip Id'leri
        return await _context.TeamMembers
            .Where(m => m.UserId == userId)
            .Select(m => m.TeamId)
            .ToListAsync();
    }
    public async Task<List<int>> GetLeaderTeamIdsAsync(ClaimsPrincipal user)
    {
        // Admin: tüm ekiplerde lider sayılır
        if (user.IsInRole(AppRoles.Admin))
            return await _context.Teams.Select(t => t.Id).ToListAsync();

        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return new List<int>();

        // Kullanıcının "Lider" rolüyle bulunduğu ekip satırları
        return await _context.TeamMembers
            .Where(m => m.UserId == userId && m.TeamRole == TeamRoles.Leader)
            .Select(m => m.TeamId)
            .ToListAsync();
    }

    public async Task<Dictionary<int, string>> GetMyTeamRolesAsync(ClaimsPrincipal user)
    {
        // Burada Admin kontrolü bilerek YOK: Admin de bir ekibe üyeyse o ekibi alır, değilse almaz
        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return new Dictionary<int, string>();

        // Kullanıcının üyelik satırları (sadece ekip Id'si ve rolü)
        var rows = await _context.TeamMembers
            .Where(m => m.UserId == userId)
            .Select(m => new { m.TeamId, m.TeamRole })
            .ToListAsync();

        // Ekip başına tek kayıt. (TeamId, UserId) için veritabanında benzersizlik kuralı yok;
        // olur da aynı ekipte iki satır varsa ToDictionary hata vermesin diye grupluyoruz.
        // Satırlardan biri Lider ise kişi o ekipte Lider sayılır.
        return rows
            .GroupBy(r => r.TeamId)
            .ToDictionary(
                g => g.Key,
                g => g.Any(r => r.TeamRole == TeamRoles.Leader) ? TeamRoles.Leader : TeamRoles.Member);
    }

    public async Task<bool> IsOwnTeamAsync(ClaimsPrincipal user, int teamId)
    {
        // IsMemberAsync'in Admin kontrolü OLMAYAN hali
        var userId = _userManager.GetUserId(user);
        if (userId == null)
            return false;

        return await _context.TeamMembers
            .AnyAsync(m => m.TeamId == teamId && m.UserId == userId);
    }

    public async Task<bool> CanViewTaskAsync(ClaimsPrincipal user, int taskId)
    {
        // Görevin hangi ekibe ait olduğu (görev → proje → ekip).
        // (int?): görev yoksa 0 değil null gelsin
        var teamId = await _context.Tasks
            .Where(t => t.Id == taskId)
            .Select(t => (int?)t.Project!.TeamId)
            .FirstOrDefaultAsync();

        if (teamId == null)
            return false; // görev yok

        // Lider ya da Admin: projedeki her görevi görür
        if (await IsLeaderAsync(user, teamId.Value))
            return true;

        // Normal üye: hâlâ ekipte olmalı...
        if (!await IsMemberAsync(user, teamId.Value))
            return false;

        // ...ve görev ona atanmış olmalı (başkalarının görevlerini göremez)
        var userId = _userManager.GetUserId(user);
        return await _context.TaskAssignments
            .AnyAsync(a => a.TaskItemId == taskId && a.UserId == userId);
    }
}