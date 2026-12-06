using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace TaskFlow.Hubs;

// SignalR hub'ı: tarayıcılar /hubs/notifications adresine bağlanıp açık bir hat tutar.
// [Authorize]: sadece giriş yapmış kullanıcılar bağlanabilir.
// SignalR her bağlantıyı çerezdeki kullanıcı Id'siyle eşleştirir; böylece
// Clients.User(userId) o kişinin açık olan TÜM sekmelerine mesaj gönderebilir.
[Authorize]
public class NotificationHub : Hub
{
    // İçi bilerek boş: tarayıcı sunucuya bir şey çağırmıyor,
    // sadece sunucu → tarayıcı yönünde mesaj gönderiyoruz (AdminController'dan).
}