namespace TaskFlow.ViewModels;

// GET /Admin/Projects sayfasının modeli: sistemdeki TÜM projeler
// (Projelerim sayfasından farklı olarak ekip üyeliğine bakmadan hepsi)
public class AdminProjectsViewModel
{
    // Tablonun satırları; boş liste ile başlar
    public List<AdminProjectRowViewModel> Projects { get; set; } = new();
}

// Tablodaki tek bir satır = bir proje
public class AdminProjectRowViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    // Projenin bağlı olduğu ekip (ekip detayına link vermek için Id de lazım)
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;

    // Ekibin lider(ler)inin kullanıcı adları.
    // Normalde tek lider olur ama TeamMembers'ta benzersizlik kuralı yok,
    // o yüzden liste tutuyoruz. Lider yoksa boş liste → view'da "—" yazacağız.
    public List<string> LeaderNames { get; set; } = new();

    // Silme onayında "şu kadar görev/yorum da silinecek" demek için
    public int TaskCount { get; set; }
    public int CommentCount { get; set; }

    // Project modelindeki gibi tarihsiz de olabilir (null)
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}