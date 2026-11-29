using System.Security.Claims;

namespace TaskFlow.Services;

// "Bu kişi bu ekipte ne yapabilir?" sorularının TEK adresi.
// Hem TeamsController (Onur) hem ProjectsController (Zeynep) bunu kullanır.
// Sistem Admin'i her ekipte hem üye hem lider sayılır.
public interface ITeamAuthorizationService
{
    // Kişi bu ekibin üyesi mi? (ekibi ve projelerini GÖREBİLİR mi?)
    Task<bool> IsMemberAsync(ClaimsPrincipal user, int teamId);

    // Kişi bu ekibin lideri mi? (ekibi/projeleri YÖNETEBİLİR mi?)
    Task<bool> IsLeaderAsync(ClaimsPrincipal user, int teamId);

    // Kişinin üyesi olduğu ekiplerin Id'leri.
    // Zeynep: proje listesini ve "Ekip seç" açılır listesini filtrelemek için.
    // Admin için TÜM ekiplerin Id'leri döner.
    Task<List<int>> GetMemberTeamIdsAsync(ClaimsPrincipal user);
    // Kişinin LİDERİ olduğu ekiplerin Id'leri (proje oluşturma/düzenleme listesi için).
    // Admin için TÜM ekiplerin Id'lerini döner.
    Task<List<int>> GetLeaderTeamIdsAsync(ClaimsPrincipal user);

    // Kişi bu görevi (görev sayfasını ve yorumlarını) görebilir mi?
    // Lider/Admin: projedeki her görevi; normal üye: sadece kendisine atanmış görevi.
    // Görev yoksa false döner (önce görevin varlığını kontrol edip 404 verin).
    Task<bool> CanViewTaskAsync(ClaimsPrincipal user, int taskId);
}