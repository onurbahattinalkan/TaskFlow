using TaskFlow.Helpers;
using TaskFlow.Models;

namespace TaskFlow.ViewModels;

// Görev sayfasındaki "Atananlar" tablosunun bir satırı
public class TaskDetailsAssignmentRow
{
    // Atamanın Id'si (durum değiştirme formu bunu sunucuya gönderir)
    public int AssignmentId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public DateTime DueDate { get; set; }      // UTC
    public DateTime AssignedAt { get; set; }   // UTC
    public TaskItemStatus Status { get; set; }

    // Bu satır giriş yapan kişinin kendi ataması mı? (tabloda vurgulanır)
    public bool IsMe { get; set; }
}

// Görev sayfasının tamamı (/Tasks/Details/5)
public class TaskDetailsViewModel
{
    public int TaskId { get; set; }
    public int ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string CategoryColor { get; set; } = CategoryColors.Default;
    public DateTime CreatedAt { get; set; }    // UTC

    // Lider ya da Admin mi? ("← Görevler" / "← Görevlerim" dönüş linki buna göre)
    public bool IsManager { get; set; }

    // Görevin atandığı kişiler (Lider/Admin herkesi, üye de aynı görevdeki herkesi görür)
    public List<TaskDetailsAssignmentRow> Assignments { get; set; } = new();

    // Görevin yorumları, eskiden yeniye (sohbet gibi yukarıdan aşağı okunur)
    public List<CommentItem> Comments { get; set; } = new();

    // Sayfanın altındaki "Yorum yaz" formu
    public CommentCreateViewModel NewComment { get; set; } = new();
}
