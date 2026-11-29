using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.ViewModels;

namespace TaskFlow.Controllers;

// Görev yorumları. Yorumlar görev sayfasında (/Tasks/Details/5) listelenir;
// bu controller sadece formdan gelen işlemleri yapar, sonra görev sayfasına geri döner.
[Authorize]
public class CommentsController : Controller
{
    private readonly AppDbContext _context;
    private readonly ITeamAuthorizationService _teamAuth;

    public CommentsController(AppDbContext context, ITeamAuthorizationService teamAuth)
    {
        _context = context;
        _teamAuth = teamAuth;
    }

    // POST: /Comments/Create  →  Görev sayfasındaki formdan yorum ekler
    // [Bind(Prefix = "NewComment")]: formdaki alan adları "NewComment.Text" biçiminde gelir
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "NewComment")] CommentCreateViewModel input)
    {
        // Görev var mı?
        if (!await _context.Tasks.AnyAsync(t => t.Id == input.TaskItemId))
            return NotFound();

        // Görevi göremeyen (ekip dışı ya da kendisine atanmamış üye) yorum da yazamaz
        if (!await _teamAuth.CanViewTaskAsync(User, input.TaskItemId))
            return Forbid();

        if (!ModelState.IsValid)
        {
            // Normalde tarayıcıdaki doğrulama bunu engeller; JavaScript kapalıysa buraya düşer.
            // İlk hata mesajını göster, yazılan metni geri koy, formun olduğu yere dön.
            TempData["CommentError"] = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Yorum kaydedilemedi.";
            TempData["CommentDraft"] = input.Text;
            return RedirectToAction("Details", "Tasks", new { id = input.TaskItemId }, "yorum-yaz");
        }

        var comment = new Comment
        {
            TaskItemId = input.TaskItemId,
            Text = input.Text.Trim(),                                   // baştaki/sondaki boşluklar atılır
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier)!,   // yazan: giriş yapan kişi (formdan ALINMAZ)
            CreatedAt = DateTime.UtcNow
        };

        _context.Comments.Add(comment);
        await _context.SaveChangesAsync();

        // PRG (Post-Redirect-Get): sayfa yenilenince yorum ikinci kez gönderilmesin.
        // "#yorum-5" ile sayfa yeni yoruma kayar ve yorum kısa süre vurgulanır.
        return RedirectToAction("Details", "Tasks", new { id = comment.TaskItemId }, $"yorum-{comment.Id}");
    }

    // POST: /Comments/Delete/7  →  Yorumu siler.
    // Yazan kişi kendi yorumunu, görevin projesindeki Lider (ve sistem Admin'i) herkesinkini silebilir.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        // Yorumu görevi ve projesiyle birlikte bul (lider kontrolü için ekip Id'si lazım)
        var comment = await _context.Comments
            .Include(c => c.TaskItem).ThenInclude(t => t!.Project)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (comment == null)
            return NotFound();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Kendi yorumu ve görevi hâlâ görebiliyor (görevden/ekipten çıkarılmamış) → silebilir
        var isOwner = comment.UserId == userId
                      && await _teamAuth.CanViewTaskAsync(User, comment.TaskItemId);

        // Değilse lider/Admin olmalı
        if (!isOwner && !await _teamAuth.IsLeaderAsync(User, comment.TaskItem!.Project!.TeamId))
            return Forbid();

        _context.Comments.Remove(comment);
        await _context.SaveChangesAsync();

        TempData["CommentSuccess"] = "Yorum silindi.";
        return RedirectToAction("Details", "Tasks", new { id = comment.TaskItemId }, "yorumlar");
    }
}
