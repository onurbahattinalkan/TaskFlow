using TaskFlow.Models;

namespace TaskFlow.Helpers;

// Görev durumlarının ekrandaki yazısı ve rengi TEK yerde dursun.
// (Görev sayfası, Kanban kartı ve sunucu mesajları bunu kullanır.)
public static class StatusHelper
{
    // Ekranda sırayla gösterilecek durumlar (butonlar bu sırayla çizilir)
    public static readonly TaskItemStatus[] All =
    {
        TaskItemStatus.Todo,
        TaskItemStatus.InProgress,
        TaskItemStatus.Done
    };

    // Durumun Türkçe yazısı: "Yapılacak" / "Devam Ediyor" / "Tamamlandı"
    public static string Text(TaskItemStatus s) => s switch
    {
        TaskItemStatus.Todo => "Yapılacak",
        TaskItemStatus.InProgress => "Devam Ediyor",
        _ => "Tamamlandı"
    };

    // Bootstrap renk adı: gri / mavi / yeşil
    // (önüne "btn-", "btn-outline-" ya da "text-bg-" eklenerek kullanılır)
    public static string Color(TaskItemStatus s) => s switch
    {
        TaskItemStatus.Todo => "secondary",
        TaskItemStatus.InProgress => "primary",
        _ => "success"
    };
}