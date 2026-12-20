// jQuery Validation'ın hazır (İngilizce) hata mesajlarını Türkçeye çevirir.
// Modeldeki [Required(ErrorMessage = "...")] gibi kuralların mesajlarını biz yazdık, zaten Türkçe.
// Bu dosya, HTML'e doğrudan yazılan kurallar (min, max, required, maxlength, type="email"...)
// tetiklendiğinde kütüphanenin kendi listesinden aldığı mesajlar için.
// {0}, {1}: kuralın değeri yerine geçer (ör. maxlength="50" → "En fazla 50 karakter...")
(function ($) {
    // Sayfada jQuery ya da doğrulama kütüphanesi yoksa hiçbir şey yapma (hata da verme)
    if (!$ || !$.validator) return;

    // Hazır mesaj listesinin üzerine Türkçe metinleri yaz
    $.extend($.validator.messages, {
        required: "Bu alan zorunludur.",
        remote: "Lütfen bu alanı düzeltin.",
        email: "Geçerli bir e-posta adresi girin.",
        url: "Geçerli bir web adresi (URL) girin.",
        date: "Geçerli bir tarih girin.",
        dateISO: "Geçerli bir tarih girin.",
        number: "Geçerli bir sayı girin.",
        digits: "Sadece rakam girin.",
        equalTo: "Aynı değeri tekrar girin.",
        maxlength: $.validator.format("En fazla {0} karakter girebilirsiniz."),
        minlength: $.validator.format("En az {0} karakter girin."),
        rangelength: $.validator.format("{0} ile {1} karakter arasında bir değer girin."),
        range: $.validator.format("{0} ile {1} arasında bir değer girin."),
        max: $.validator.format("{0} ya da daha küçük bir değer girin."),
        min: $.validator.format("{0} ya da daha büyük bir değer girin."),
        step: $.validator.format("{0} değerinin katı olan bir değer girin.")
    });
})(window.jQuery);