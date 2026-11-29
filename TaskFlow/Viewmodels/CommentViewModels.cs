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
