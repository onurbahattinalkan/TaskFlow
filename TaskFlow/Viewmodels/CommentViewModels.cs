using System.ComponentModel.DataAnnotations;
using System.Globalization;
using TaskFlow.Helpers;

namespace TaskFlow.ViewModels;

// Görev sayfasındaki yorum listesinin bir satırı
public class CommentItem
{
    public int Id { get; set; }
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }    // UTC

    // Yorumu yazan kişi
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;

    // Giriş yapan kişinin kendi yorumu mu? ("sen" rozeti ve vurgu için)
    public bool IsMine { get; set; }

    // Sil butonu görünsün mü? Yazan kişi kendi yorumunu, Lider/Admin herkesinkini silebilir.
    public bool CanDelete { get; set; }

    // Yuvarlak avatarın içindeki harf: kullanıcı adının ilk harfi (Türkçe büyük harf: i → İ)
    public string Initial =>
        string.IsNullOrEmpty(UserName) ? "?" : UserName[..1].ToUpper(CultureInfo.GetCultureInfo("tr-TR"));

    // Avatar rengi: kategori paletinden, kullanıcı adına göre HEP AYNI renk seçilir
    // (harf kodlarının toplamı % renk sayısı → aynı kişi her yorumda aynı renkte görünür)
    public string AvatarColor
    {
        get
        {
            var colors = CategoryColors.All.Keys.ToList();
            var sum = UserName.Sum(c => (int)c);
            return colors[sum % colors.Count];
        }
    }
}

// Görev sayfasındaki "Yorum yaz" formu
public class CommentCreateViewModel
{
    // Yorumun yazıldığı görev (gizli alan)
    public int TaskItemId { get; set; }

    // Comment modelindeki kurallarla aynı: zorunlu, en fazla 1000 karakter.
    // [Required] sadece boşluklardan oluşan metni de boş sayar.
    [Required(ErrorMessage = "Yorum boş olamaz.")]
    [StringLength(1000, ErrorMessage = "Yorum en fazla 1000 karakter olabilir.")]
    [Display(Name = "Yorum")]
    public string Text { get; set; } = string.Empty;
}
