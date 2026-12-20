using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels;

// "Onay mailini tekrar gönder" formunun verisi: sadece e-posta
public class ResendConfirmationViewModel
{
    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;
}
