using Microsoft.AspNetCore.Authorization;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Models;

namespace TaskFlow.Controllers;

// Herkese açık sayfalar: tanıtım (ana sayfa), hata ve durum kodu sayfaları
[AllowAnonymous]
public class HomeController : Controller
{
    // GET: /  →  Tanıtım sayfası (giriş yapmış kullanıcıya "Projelerime git" butonu çıkar)
    public IActionResult Index()
    {
        return View();
    }

    // Beklenmeyen hata (500) olduğunda Program.cs'teki UseExceptionHandler buraya yönlendirir.
    // ResponseCache: hata sayfası tarayıcıda saklanmasın
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    // GET: /Home/StatusPage/404  →  "Sayfa bulunamadı" gibi durum kodu sayfaları.
    // Program.cs'teki UseStatusCodePagesWithReExecute, gövdesi boş 4xx cevaplarda burayı çalıştırır
    // (ör. controller'daki NotFound()). id: durum kodu (404, 400...).
    // Not: metot adı "StatusCode" olamaz, Controller sınıfında aynı adlı hazır bir metot var.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StatusPage(int id)
    {
        // Cevabın durum kodu orijinal kod kalsın (404 sayfası 200 dönmesin)
        Response.StatusCode = id;
        return View(id);
    }
}
