using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Helpers;
using TaskFlow.Models;

namespace TaskFlow.ViewComponents;

// _Layout'ta her sayfada çalışan küçük parça.
// Giriş yapan kişinin bekleyen bir rol bildirimi varsa kutuyu gösterir ve mesajı siler (bir kez görünsün).
// Adı "RoleNotice": _Layout'ta Component.InvokeAsync("RoleNotice") ile çağrılır.
public class RoleNoticeViewComponent : ViewComponent
{
    private readonly UserManager<ApplicationUser> _userManager;

    public RoleNoticeViewComponent(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        // Giriş yapmamış ziyaretçi: hiçbir şey gösterme, veritabanına da gitme
        if (UserClaimsPrincipal.Identity?.IsAuthenticated != true)
        {
            return Content(string.Empty);
        }

        // Çerezdeki Id'den kullanıcıyı bul
        var user = await _userManager.GetUserAsync(UserClaimsPrincipal);
        if (user == null)
        {
            return Content(string.Empty);
        }

        // Bekleyen mesaj var mı?
        var message = await _userManager.GetAuthenticationTokenAsync(user, RoleNotice.Provider, RoleNotice.Name);
        if (string.IsNullOrEmpty(message))
        {
            return Content(string.Empty);
        }

        // Bir kez gösterilecek: hemen sil (sayfa yenilenince tekrar çıkmaz)
        await _userManager.RemoveAuthenticationTokenAsync(user, RoleNotice.Provider, RoleNotice.Name);

        // Views/Shared/Components/RoleNotice/Default.cshtml'i mesajla birlikte çiz
        return View("Default", message);
    }
}