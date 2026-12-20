using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using TaskFlow.Helpers;
using TaskFlow.Models;

namespace TaskFlow.ViewModels;

// Formdaki bir kişi satırı: seçildi mi + deadline'ı
public class AssigneeInput
{
    // Formda gizli alan olarak gelir.
    // Nullable açık olduğu için ASP.NET buraya gizlice İngilizce mesajlı [Required] ekliyordu; açıkça Türkçe yazıyoruz.
    [Required(ErrorMessage = "Kişi bilgisi eksik.")]
    public string UserId { get; set; } = string.Empty;

    // Sadece ekranda göstermek için; formdan GELMEZ.
    // [ValidateNever]: "zorunlu alan" kontrolüne girmesin (Nullable açık olduğu için gerekli)
    [ValidateNever]
    public string UserName { get; set; } = string.Empty;

    [ValidateNever]
    public string FullName { get; set; } = string.Empty;

    // Checkbox işaretli mi
    public bool Selected { get; set; }

    // Türkiye saatiyle seçilen deadline (datetime-local kutusu). Kaydederken UTC'ye çevrilir.
    [Display(Name = "Deadline")]
    public DateTime? DueDate { get; set; }
}

// Yeni görev formunun tamamı
public class TaskCreateViewModel
{
    // 0 → yeni görev, 0'dan büyük → düzenlenen görevin Id'si
    public int TaskId { get; set; }
    // Hangi projeye ekleniyor (gizli alan)
    public int ProjectId { get; set; }

    [Required(ErrorMessage = "Görev adı zorunludur.")]
    [StringLength(200, ErrorMessage = "Görev adı en fazla 200 karakter olabilir.")]
    [Display(Name = "Görev Adı")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Açıklama en fazla 2000 karakter olabilir.")]
    [Display(Name = "Açıklama")]
    public string? Description { get; set; }

    // Mevcut kategorilerden seçilen (boş olabilir: yeni kategori yazıldıysa)
    [Display(Name = "Kategori")]
    public int? CategoryId { get; set; }

    // Yeni kategori adı (doluysa CategoryId yerine bu kullanılır)
    [StringLength(50, ErrorMessage = "Kategori adı en fazla 50 karakter olabilir.")]
    [Display(Name = "Yeni kategori")]
    public string? NewCategoryName { get; set; }
    
    [Required(ErrorMessage = "Paletten bir renk seçin.")]
    // Yeni kategorinin rengi (paletten)
    public string NewCategoryColor { get; set; } = CategoryColors.Default;

    // Ekibin tüm üyeleri; işaretli olanlara atanır
    public List<AssigneeInput> Assignees { get; set; } = new();
}

// Listede tek bir atama satırı
public class TaskListRow
{
    public int TaskId { get; set; }
    public int AssignmentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string CategoryColor { get; set; } = CategoryColors.Default;
    public DateTime DueDate { get; set; }      // UTC
    public DateTime AssignedAt { get; set; }   // UTC
    public DateTime CreatedAt { get; set; }    // UTC (eşit deadline'da sıralama için)
    public TaskItemStatus Status { get; set; }

    // Görevin yorum sayısı (listede "💬 3" rozeti; 0 ise gösterilmez)
    public int CommentCount { get; set; }
}

// Bir kişinin görevleri (listede bir grup)
public class TaskGroup
{
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public List<TaskListRow> Rows { get; set; } = new();
}

// Yönetici "Görevler" sayfasının tamamı
public class TaskManageViewModel
{
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;

    // Üstteki form
    public TaskCreateViewModel Form { get; set; } = new();

    // Formdaki kategori açılır listesi
    public List<Category> Categories { get; set; } = new();

    // Alttaki kişiye göre gruplu liste (filtre uygulanmış hali)
    public List<TaskGroup> Groups { get; set; } = new();

    // Projedeki TÜM atamaların sayısı (filtreden bağımsız).
    // 0 ise "henüz görev yok", 0'dan büyük ama Groups boşsa "filtreye uyan görev yok" yazılır.
    public int TotalCount { get; set; }

    // Listenin üstündeki filtre çubuğunun bilgileri
    public TaskListFilter Filter { get; set; } = new();
}

// Görev listesindeki durum filtresi (adres çubuğunda ?status=InProgress gibi görünür)
public enum TaskStatusFilter
{
    All,          // Tümü
    Todo,         // Yapılacak
    InProgress,   // Devam Ediyor
    Done,         // Tamamlandı
    Overdue       // Gecikmiş: tamamlanmamış ve deadline'ı geçmiş (gerçek bir durum değil, hesaplanır)
}

// Görev listesinin filtresi: seçili durum + arama + sekmelerdeki sayılar
public class TaskListFilter
{
    // Seçili sekme
    public TaskStatusFilter Status { get; set; } = TaskStatusFilter.All;

    // Arama kutusuna yazılan (temizlenmiş) metin; arama yoksa null
    public string? Search { get; set; }

    // Her sekmenin yanındaki sayı (arama uygulanmış, durum filtresi uygulanmamış:
    // "rapor" aranırken "Devam Ediyor (2)" → rapor geçen 2 atama devam ediyor demek)
    public Dictionary<TaskStatusFilter, int> Counts { get; set; } = new();

    // Filtreden sonra listede kalan atama sayısı
    public int ShownCount { get; set; }

    // Bir filtre seçili mi? ("Filtreleri temizle" linki buna göre çıkar)
    public bool IsActive => Status != TaskStatusFilter.All || Search != null;

    // Sekmelerin sırası
    public static readonly TaskStatusFilter[] All =
    {
        TaskStatusFilter.All,
        TaskStatusFilter.Todo,
        TaskStatusFilter.InProgress,
        TaskStatusFilter.Done,
        TaskStatusFilter.Overdue
    };

    // Adres çubuğundan gelen yazıyı filtreye çevirir. Tanınmayan değer → Tümü.
    // ("inprogress", "InProgress" ve "1" kabul edilir; "7" ya da "abc" Tümü olur, hata sayfası çıkmaz.)
    public static TaskStatusFilter Parse(string? value) =>
        Enum.TryParse<TaskStatusFilter>(value, ignoreCase: true, out var s) && Enum.IsDefined(s)
            ? s
            : TaskStatusFilter.All;

    // Bir atama satırı bu sekmeye uyuyor mu?
    public static bool Matches(TaskListRow row, TaskStatusFilter filter, DateTime nowUtc) => filter switch
    {
        TaskStatusFilter.Todo => row.Status == TaskItemStatus.Todo,
        TaskStatusFilter.InProgress => row.Status == TaskItemStatus.InProgress,
        TaskStatusFilter.Done => row.Status == TaskItemStatus.Done,
        TaskStatusFilter.Overdue => row.Status != TaskItemStatus.Done && row.DueDate < nowUtc,
        _ => true   // Tümü
    };

    // Sekmenin yazısı
    public static string Text(TaskStatusFilter filter) => filter switch
    {
        TaskStatusFilter.Todo => "Yapılacak",
        TaskStatusFilter.InProgress => "Devam Ediyor",
        TaskStatusFilter.Done => "Tamamlandı",
        TaskStatusFilter.Overdue => "Gecikmiş",
        _ => "Tümü"
    };

    // Sekmedeki sayı rozetinin rengi: listedeki durum rozetleriyle aynı (gri / mavi / yeşil)
    public static string BadgeCss(TaskStatusFilter filter) => filter switch
    {
        TaskStatusFilter.Todo => "text-bg-secondary",
        TaskStatusFilter.InProgress => "text-bg-primary",
        TaskStatusFilter.Done => "text-bg-success",
        TaskStatusFilter.Overdue => "text-bg-danger",
        _ => "text-bg-light border"
    };
}
// Ortak form partial'ının (_TaskFormFields) modeli
public class TaskFormModel
{
    public TaskCreateViewModel Form { get; set; } = new();
    public List<Category> Categories { get; set; } = new();

    // Düzenleme mi? (id ön eki ve deadline "min" sınırı buna göre değişir)
    public bool IsEdit { get; set; }
}
// "Görevlerim" Kanban panosu: giriş yapan kişinin atamaları, üç sütuna ayrılmış
public class KanbanViewModel
{
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;

    public List<TaskListRow> Todo { get; set; } = new();        // Atanan
    public List<TaskListRow> InProgress { get; set; } = new();  // Devam Eden
    public List<TaskListRow> Done { get; set; } = new();        // Biten

    // Arama kutusuna yazılan (temizlenmiş) metin; arama yoksa null
    public string? Search { get; set; }

    // Kişinin bu projedeki TÜM görev sayısı (aramadan bağımsız)
    public int TotalCount { get; set; }

    // Aramadan sonra panoda görünen kart sayısı
    public int ShownCount => Todo.Count + InProgress.Count + Done.Count;
}