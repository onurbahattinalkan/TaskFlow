using System.Text;

namespace TaskFlow.Helpers;

// Görev listelerindeki arama kutusunun karşılaştırma kuralları.
//
// Büyük/küçük harf ve Türkçe karakter farkı ÖNEMSİZ:
//   "gorev" → "Görev", "ISTANBUL" → "İstanbul", "api" → "API" bulunur.
// Birden çok kelime yazılırsa HEPSİ geçmeli (sırası önemli değil):
//   "rapor zeynep" → başlığında "rapor" geçen VE Zeynep'e atanmış görev.
public static class SearchHelper
{
    // Arama kutusuna en fazla kaç karakter alınır (fazlası kesilir)
    public const int MaxLength = 100;

    // Veritabanında "büyük/küçük harf duyarsız EŞİTLİK" için ILIKE kalıbı hazırlar.
    // ILIKE'ta % (herhangi metin) ve _ (tek karakter) joker karakterdir; ad içinde geçerlerse
    // ("Test_1" gibi) düz karakter sayılsınlar diye önlerine \ koyuyoruz (PostgreSQL'in varsayılan kaçış karakteri).
    // Kullanım: EF.Functions.ILike(c.Name, SearchHelper.EscapeLike(ad))
    public static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

    // Metni karşılaştırılabilir hale getirir: küçük harf + Türkçe harfler Latin karşılığına.
    // Neden ToLower() yetmiyor? Türkçe kültürde "I".ToLower() = "ı", İngilizcede "i"dir;
    // kullanıcı "api" yazınca "API"yi bulamazdı. Bütün i/ı/İ/I'yı aynı harf sayıyoruz.
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);

        foreach (var ch in text)
        {
            sb.Append(ch switch
            {
                'İ' or 'I' or 'ı' => 'i',
                'Ş' or 'ş' => 's',
                'Ğ' or 'ğ' => 'g',
                'Ü' or 'ü' => 'u',
                'Ö' or 'ö' => 'o',
                'Ç' or 'ç' => 'c',
                _ => char.ToLowerInvariant(ch)
            });
        }

        return sb.ToString();
    }

    // Kutuya yazılanı temizler: baştaki/sondaki boşluklar silinir, çok uzunsa kesilir.
    // Boşsa null döner (adreste "q=" görünmesin diye).
    public static string? Clean(string? query)
    {
        var q = query?.Trim();

        if (string.IsNullOrEmpty(q))
            return null;

        return q.Length > MaxLength ? q[..MaxLength] : q;
    }

    // Aranan metni normalize edilmiş kelimelere böler: "  Rapor  ZEYNEP " → ["rapor", "zeynep"]
    public static string[] Words(string? query) =>
        // (char[]?)null: her türlü boşluğa (boşluk, tab, satır sonu) göre böl
        Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // Kelimelerin HEPSİ alanlardan en az birinde geçiyor mu?
    // words boşsa (arama yoksa) her satır uyar.
    public static bool Matches(string[] words, params string?[] fields)
    {
        if (words.Length == 0)
            return true;

        // Alanları tek metinde birleştir ("\n" ile: iki alanın sonu-başı birleşip yanlış eşleşmesin)
        var haystack = Normalize(string.Join("\n", fields));

        return words.All(w => haystack.Contains(w, StringComparison.Ordinal));
    }
}
