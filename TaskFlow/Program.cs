using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using Microsoft.AspNetCore.Identity;   // AddIdentity, IdentityRole için
using TaskFlow.Models;                 // ApplicationUser için
using TaskFlow.Services;
using System.Text.Json.Serialization;   // JsonStringEnumConverter için
using TaskFlow.Hubs;                    // NotificationHub için

var builder = WebApplication.CreateBuilder(args);

//veritabanının nerede ve ona nasıl bağlanılacağını belirtir
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
//AppDbContext'i uygulamaya tanıtır ve veritabanı bağlantısını yapılandırır
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

// ASP.NET Identity: kullanıcı + rol sistemini açıyoruz.
// AddDefaultIdentity yerine AddIdentity kullanıyoruz çünkü:
//  - AddDefaultIdentity hazır İngilizce sayfaları getirir, biz kendimiz yazacağız
//  - AddIdentity rol desteğini (IdentityRole) de birlikte açar
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // E-postasını onaylamamış kullanıcı giriş yapamaz
        options.SignIn.RequireConfirmedEmail = true;

        // Aynı e-posta ile ikinci hesap açılamaz (giriş e-posta ile olacak)
        options.User.RequireUniqueEmail = true;

        // Kullanıcı adında izin verilen karakterler.
        // Varsayılan listede Türkçe harf yok; "çağrı" gibi adlar reddedilirdi.
        options.User.AllowedUserNameCharacters =
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ" +
            "çğıöşüÇĞİÖŞÜ0123456789-._";

        // Şifre kuralları
        options.Password.RequiredLength = 6;              // en az 6 karakter
        options.Password.RequireDigit = true;             // en az 1 rakam
        options.Password.RequireLowercase = true;         // en az 1 küçük harf
        options.Password.RequireUppercase = false;        // büyük harf şart değil
        options.Password.RequireNonAlphanumeric = false;  // sembol şart değil

        // 5 yanlış şifreden sonra hesap 5 dakika kilitlenir (kaba kuvvet saldırısına karşı)
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    // Kullanıcıları ve rolleri AppDbContext üzerinden PostgreSQL'de sakla
    .AddEntityFrameworkStores<AppDbContext>()
    // E-posta onay linki ve şifre sıfırlama için tek kullanımlık kod (token) üreticileri
    .AddDefaultTokenProviders()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>();

// Giriş çerezi (cookie) ayarları
builder.Services.ConfigureApplicationCookie(options =>
{
    // Giriş yapmamış biri [Authorize] olan bir sayfaya girerse buraya yönlendirilir
    options.LoginPath = "/Account/Login";

    // Giriş yapmış ama yetkisi olmayan biri buraya yönlendirilir
    options.AccessDeniedPath = "/Account/AccessDenied";

    // Çerez 7 gün geçerli kalır
    options.ExpireTimeSpan = TimeSpan.FromDays(7);

    // Kullanıcı siteyi kullandıkça bu 7 gün yeniden başlar
    // (aktif kullanıcıyı sürekli çıkış yaptırmamak için)
    options.SlidingExpiration = true;

    // API isteklerinde yönlendirme YAPMA, düz durum kodu dön.
    // Varsayılan davranış: giriş yoksa Login sayfasına, yetki yoksa AccessDenied sayfasına 302 yönlendirme.
    // Tarayıcı için doğru, ama API'yi çağıran program (Swagger, mobil uygulama) HTML sayfa değil
    // 401 / 403 bekler. Bu yüzden adres /api ile başlıyorsa yönlendirme yerine kod dönüyoruz.
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized; // giriş yapılmamış
            return Task.CompletedTask;
        }

        // API değilse eski davranış: Login sayfasına yönlendir
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden; // giriş var, yetki yok
            return Task.CompletedTask;
        }

        // API değilse eski davranış: "Erişim reddedildi" sayfasına yönlendir
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});


// Güvenlik damgası kontrolü (SecurityStampValidator):
// Giriş çerezi belirli aralıklarla veritabanıyla karşılaştırılır ve kullanıcının rolleri yeniden okunur.
// Varsayılan aralık 30 dakika; sıfır yapınca HER istekte kontrol edilir.
// Böylece Admin birinin rolünü değiştirdiğinde o kişi çıkış yapmadan,
// bir sonraki tıklamasında yeni rolüyle devam eder.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.Zero;
});


// "EmailSettings" bölümünü EmailSettings sınıfına bağla
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));

// Biri IEmailService isterse ona SmtpEmailService ver.
// AddTransient: her istendiğinde yeni bir nesne oluşturulur (servis durumsuz olduğu için uygun)
builder.Services.AddTransient<IEmailService, SmtpEmailService>();

// Ekip yetki servisi. Scoped: AppDbContext'e bağlı olduğu için onunla aynı ömürde
// (her HTTP isteği için bir tane) olmalı.
builder.Services.AddScoped<ITeamAuthorizationService, TeamAuthorizationService>();

// MVC sayfaları + API controller'ları
builder.Services.AddControllersWithViews(options =>
{
    // Model bağlama mesajları: formdan gelen yazı C# türüne (int, tarih...) çevrilemeyince
    // ASP.NET'in yazdığı hazır mesajlar. Varsayılanları İngilizce; hepsini Türkçe yapıyoruz.
    // Bu hata olunca [Required(ErrorMessage = ...)] gibi kendi mesajlarımız devreye giremiyor.
    var m = options.ModelBindingMessageProvider;

    // "abc" yazılan sayı alanı → "'abc' değeri Ekip için geçerli değil."
    m.SetAttemptedValueIsInvalidAccessor((value, field) => $"'{value}' değeri {field} için geçerli değil.");
    m.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"'{value}' değeri geçerli değil.");

    // Boş gelen sayı/tarih alanı
    m.SetValueIsInvalidAccessor(value => $"'{value}' değeri geçersiz.");
    m.SetValueMustNotBeNullAccessor(field => $"{field} alanı boş bırakılamaz.");
    m.SetMissingKeyOrValueAccessor(() => "Bu alan zorunludur.");
    m.SetMissingBindRequiredValueAccessor(field => $"{field} alanı için değer gönderilmedi.");
    m.SetMissingRequestBodyRequiredValueAccessor(() => "İstek gövdesi boş olamaz.");

    // Değer okunamadı (bozuk istek)
    m.SetUnknownValueIsInvalidAccessor(field => $"{field} için girilen değer geçersiz.");
    m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Girilen değer geçersiz.");

    // Tarayıcı tarafında da kullanılır (data-val-number): sayı alanına harf yazılınca
    m.SetValueMustBeANumberAccessor(field => $"{field} alanına bir sayı girin.");
    m.SetNonPropertyValueMustBeANumberAccessor(() => "Bu alana bir sayı girin.");
})

    // JSON'da enum'lar sayı yerine metin olsun: Status = "Todo" (0 değil)
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// SignalR: sunucunun tarayıcıya anlık mesaj gönderebilmesi için (rol değişince yönlendirme)
builder.Services.AddSignalR();

// Swagger: API uç noktalarını tarayıp belge (OpenAPI) üretir
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    // Swagger sayfasının başlığı ve açıklaması
    o.SwaggerDoc("v1", new()
    {
        Title = "TaskFlow API",
        Version = "v1",
        Description = "TaskFlow görev yönetimi için REST API (CRUD)."
    });
    // Derleyicinin ürettiği XML yorum dosyası (TaskFlow.xml): açıklamalar Swagger'da görünsün
    var xmlFile = $"{typeof(Program).Assembly.GetName().Name}.xml";
    o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
});

var app = builder.Build();

// Açılışta rolleri ve admin hesabını oluştur.
// UserManager/RoleManager "scoped" servislerdir: normalde her HTTP isteği için bir tane oluşur.
// Şu an bir istek olmadığı için geçici bir scope (kapsam) açıp servisleri onun içinden alıyoruz.
using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);

    // Gösterim için örnek veri (sadece Development + user-secrets'ta DemoData:Enabled = true ise).
    // Admin hesabını kullandığı için DbSeeder'dan SONRA çağrılır.
    await DemoDataSeeder.SeedAsync(scope.ServiceProvider);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Gövdesi boş 4xx cevaplarda (ör. controller'daki NotFound()) tarayıcıda boş sayfa yerine
// Türkçe durum sayfası göster (/Home/StatusPage/404).
// API (/api) ve SignalR (/hubs) adresleri hariç: onları HTML değil program okur,
// düz durum kodu (veya JSON) almaları gerekir.
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/hubs"),
    branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusPage/{0}"));

// Swagger sayfası sadece geliştirme ortamında açık
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();     // /swagger/v1/swagger.json belgesini sunar
    app.UseSwaggerUI(o => o.DocumentTitle = "TaskFlow API");  // /swagger arayüzü
}



app.UseHttpsRedirection();
app.UseRouting();

// ÖNCE kimlik doğrulama: "Bu istek kimden geliyor?" (tarayıcıdaki giriş çerezini okur)
app.UseAuthentication(); // kimsin ?
app.UseAuthorization(); // yetkin var mı ?

app.MapStaticAssets();



app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// SignalR hub'ının adresi: tarayıcıdaki bağlantı kodu buraya bağlanır
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();
