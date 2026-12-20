using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Models;

namespace TaskFlow.Data;

// Gösterim (demo) için örnek veri: kullanıcılar, ekipler, projeler, kategoriler, görevler, atamalar, yorumlar.
// Sadece geliştirme ortamında ve user-secrets'ta "DemoData:Enabled" = true ise çalışır.
// Demo ekibi zaten varsa hiçbir şey yapmaz; bu yüzden her açılışta tekrar veri eklenmez.
public static class DemoDataSeeder
{
    // Bu isimde bir ekip varsa demo veri daha önce eklenmiş demektir
    private const string MarkerTeamName = "Mobil Uygulama Ekibi";

    public static async Task SeedAsync(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>();
        var env = services.GetRequiredService<IWebHostEnvironment>();
        var logger = services.GetRequiredService<ILogger<Program>>();
        var context = services.GetRequiredService<AppDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        // ---------- 0) Çalışmalı mı? ----------
        // Canlı ortamda asla örnek veri eklenmesin
        if (!env.IsDevelopment())
            return;

        // Ayar açık değilse sessizce çık (varsayılan: kapalı)
        if (!config.GetValue<bool>("DemoData:Enabled"))
            return;

        // Demo kullanıcıların şifresi koda yazılmaz, user-secrets'tan okunur
        var password = config["DemoData:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("DemoData:Password ayarı eksik, örnek veri eklenmedi. (user-secrets'ı kontrol edin)");
            return;
        }

        // Daha önce eklendiyse tekrar ekleme
        if (await context.Teams.AnyAsync(t => t.Name == MarkerTeamName))
        {
            logger.LogInformation("Örnek veri zaten mevcut, atlandı.");
            return;
        }

        // ---------- 1) Kullanıcılar ----------
        // Anahtar: kod içinde kişiye kısa adla ulaşmak için ("ayse" → ApplicationUser)
        var userSpecs = new (string Key, string UserName, string FullName)[]
        {
            ("ayse",   "ayse.yilmaz",  "Ayşe Yılmaz"),
            ("mehmet", "mehmet.kaya",  "Mehmet Kaya"),
            ("elif",   "elif.demir",   "Elif Demir"),
            ("can",    "can.ozturk",   "Can Öztürk"),
            ("selin",  "selin.arslan", "Selin Arslan"),
            ("burak",  "burak.celik",  "Burak Çelik")
        };

        var users = new Dictionary<string, ApplicationUser>();

        foreach (var spec in userSpecs)
        {
            // Yarım kalmış önceki bir denemeden kalan kullanıcı varsa onu kullan
            var user = await userManager.FindByNameAsync(spec.UserName);

            if (user == null)
            {
                user = new ApplicationUser
                {
                    UserName = spec.UserName,
                    // example.com: örnekler için ayrılmış alan adı, gerçek bir kişiye mail gitmez
                    Email = $"{spec.UserName}@example.com",
                    FullName = spec.FullName,
                    // Demo hesapları onay maili beklemeden giriş yapabilsin
                    EmailConfirmed = true
                };

                // Şifre kuralları (rakam, küçük harf) burada da geçerli
                var result = await userManager.CreateAsync(user, password);
                if (!result.Succeeded)
                {
                    var errors = string.Join(" | ", result.Errors.Select(e => e.Description));
                    logger.LogError("Demo kullanıcısı {UserName} oluşturulamadı: {Errors}", spec.UserName, errors);
                    return;
                }

                // Kayıt olan herkes gibi demo kullanıcıları da "User" rolünde
                await userManager.AddToRoleAsync(user, AppRoles.User);
            }

            users[spec.Key] = user;
        }

        // Admin (DbSeeder oluşturdu) bir ekipte üye olsun: Projelerim sayfası boş görünmesin.
        // Bulunamazsa (ayar eksikse) admin'siz devam edilir.
        var adminEmail = config["AdminUser:Email"];
        var admin = string.IsNullOrWhiteSpace(adminEmail) ? null : await userManager.FindByEmailAsync(adminEmail);

        // ---------- 2) Tarih yardımcıları ----------
        // Tüm tarihler "şimdi"ye göre verilir: gösterim günü de "gecikti / kaldı" yazıları anlamlı olur
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(DateTime.Today);

        DateTime DaysAgo(double days) => now.AddDays(-days);
        DateTime HoursAgo(double hours) => now.AddHours(-hours);
        DateTime InHours(double hours) => now.AddHours(hours);

        // ---------- 3) Ekipler ve üyelikler ----------
        // Ekip oluşturan yardımcı: ilk kişi Lider, diğerleri Üye
        Team NewTeam(string name, string description, string leaderKey, params string[] memberKeys)
        {
            var team = new Team { Name = name, Description = description, CreatedAt = DaysAgo(45) };

            team.Members.Add(new TeamMember
            {
                User = users[leaderKey],
                TeamRole = TeamRoles.Leader,
                JoinedAt = team.CreatedAt
            });

            foreach (var key in memberKeys)
            {
                team.Members.Add(new TeamMember
                {
                    User = users[key],
                    TeamRole = TeamRoles.Member,
                    JoinedAt = team.CreatedAt.AddDays(1)
                });
            }

            return team;
        }

        // Ayşe: Mobil'de Lider, Web'de Üye → Projelerim'deki Lider/Üye sekmeleri dolu görünür
        var mobileTeam = NewTeam(MarkerTeamName, "Kampüs ve yemekhane mobil uygulamalarını geliştiren ekip.",
            "ayse", "mehmet", "elif", "can");
        var webTeam = NewTeam("Web Geliştirme Ekibi", "Kurumsal web sitesinin yenilenmesinden sorumlu ekip.",
            "mehmet", "ayse", "selin", "burak");
        // Admin bu ekipte DEĞİL → Tüm Projeler sayfası ve 🛡️ uyarısı gösterilebilir
        var marketingTeam = NewTeam("Pazarlama Ekibi", "Etkinlik ve sosyal medya tanıtımlarını yürüten ekip.",
            "selin", "burak", "elif");

        if (admin != null)
        {
            mobileTeam.Members.Add(new TeamMember
            {
                User = admin,
                TeamRole = TeamRoles.Member,
                JoinedAt = mobileTeam.CreatedAt.AddDays(2)
            });
        }

        // ---------- 4) Projeler ve kategoriler ----------
        Project NewProject(Team team, string name, string description, int startDaysAgo, int endInDays,
            params (string Name, string Color)[] categories)
        {
            var project = new Project
            {
                Team = team,
                Name = name,
                Description = description,
                StartDate = today.AddDays(-startDaysAgo),
                EndDate = today.AddDays(endInDays)
            };

            // Renkler CategoryColors paletinden
            foreach (var c in categories)
                project.Categories.Add(new Category { Name = c.Name, Color = c.Color });

            // Ekibin listesine de ekle: EF kaydederken ekipten başlayıp bu listeyi dolaşır,
            // listede olmayan proje veritabanına yazılmaz
            team.Projects.Add(project);
            return project;
        }

        var campusApp = NewProject(mobileTeam, "Kampüs Mobil Uygulaması",
            "Öğrencilerin ders programı, duyuru ve bildirimlere tek uygulamadan ulaşması.", 30, 45,
            ("Geliştirme", "#0d6efd"), ("Tasarım", "#6f42c1"), ("Hata", "#dc3545"), ("Test", "#198754"));

        var menuApp = NewProject(mobileTeam, "Yemekhane Menü Uygulaması",
            "Günlük yemekhane menüsü, kalori ve alerjen bilgisi.", 10, 60,
            ("Geliştirme", "#0d6efd"), ("Tasarım", "#6f42c1"), ("Dokümantasyon", "#6c757d"));

        var website = NewProject(webTeam, "Kurumsal Web Sitesi Yenileme",
            "Eski sitenin yeni tasarıma ve mobil uyumlu yapıya taşınması.", 40, 20,
            ("Geliştirme", "#0d6efd"), ("Tasarım", "#6f42c1"), ("Hata", "#dc3545"), ("SEO", "#fd7e14"));

        var campaign = NewProject(marketingTeam, "Bahar Şenliği Tanıtım Kampanyası",
            "Bahar şenliği için afiş, sosyal medya ve etkinlik hazırlıkları.", 5, 30,
            ("Sosyal Medya", "#d63384"), ("İçerik", "#fd7e14"), ("Etkinlik", "#20c997"));

        // ---------- 5) Görevler, atamalar ve yorumlar ----------
        // Görev oluşturan yardımcı. assignments: (kişi, deadline, durum)
        TaskItem NewTask(Project project, string categoryName, string title, string description,
            double createdDaysAgo, params (string UserKey, DateTime Due, TaskItemStatus Status)[] assignments)
        {
            var task = new TaskItem
            {
                Project = project,
                Category = project.Categories.First(c => c.Name == categoryName),
                Title = title,
                Description = description,
                CreatedAt = DaysAgo(createdDaysAgo)
            };

            foreach (var a in assignments)
            {
                task.Assignments.Add(new TaskAssignment
                {
                    User = ResolveUser(a.UserKey),
                    DueDate = a.Due,
                    Status = a.Status,
                    AssignedAt = task.CreatedAt
                });
            }

            project.Tasks.Add(task);
            return task;
        }

        // Yoruma yazan kişiyi ve zamanını ekler
        void AddComment(TaskItem task, string userKey, double hoursAgo, string text)
        {
            task.Comments.Add(new Comment
            {
                User = ResolveUser(userKey),
                Text = text,
                CreatedAt = HoursAgo(hoursAgo)
            });
        }

        // "admin" anahtarı Admin hesabına, diğerleri demo kullanıcılarına karşılık gelir
        ApplicationUser ResolveUser(string key) => key == "admin" ? admin! : users[key];

        // Kısaltmalar (okunabilirlik için)
        const TaskItemStatus Todo = TaskItemStatus.Todo;
        const TaskItemStatus Doing = TaskItemStatus.InProgress;
        const TaskItemStatus Done = TaskItemStatus.Done;

        // --- Kampüs Mobil Uygulaması ---
        NewTask(campusApp, "Tasarım", "Giriş ekranı tasarımı",
            "Açık ve koyu tema için giriş ekranı taslakları.", 25,
            ("elif", DaysAgo(15), Done));

        var resetTask = NewTask(campusApp, "Geliştirme", "Şifre sıfırlama ekranı",
            "E-posta ile gelen kodla şifre yenileme akışı.", 12,
            ("mehmet", InHours(48), Doing),
            ("can", InHours(120), Todo));
        AddComment(resetTask, "ayse", 50, "E-posta ile kod gönderme akışını kullanalım, SMS'e gerek yok.");
        AddComment(resetTask, "mehmet", 40, "Tamam, kodun geçerlilik süresini 15 dakika yapıyorum.");
        AddComment(resetTask, "can", 5, "Arayüz tarafını yarın bitiririm.");

        // Gecikmiş görev (kırmızı "gecikti")
        var pushTask = NewTask(campusApp, "Geliştirme", "Bildirim servisi entegrasyonu",
            "Duyurular için anlık bildirim (push) altyapısı.", 10,
            ("can", InHours(-26), Doing));
        AddComment(pushTask, "can", 20, "Servis anahtarlarını bekliyorum, o yüzden gecikti.");
        AddComment(pushTask, "ayse", 10, "Anahtarları özelden ilettim.");

        // 24 saatten az kalmış görev (sarı uyarı)
        var dateBug = NewTask(campusApp, "Hata", "Ders programında tarih hatası",
            "Pazar günleri haftanın yanlış günü gösteriliyor.", 4,
            ("mehmet", InHours(8), Todo));
        AddComment(dateBug, "mehmet", 30, "Hata sadece Pazar günleri oluşuyor, hafta başlangıcı yanlış hesaplanıyor.");

        NewTask(campusApp, "Test", "Android cihazlarda test",
            "Farklı ekran boyutlarında uygulamanın denenmesi.", 6,
            ("elif", InHours(-40), Todo),
            ("can", InHours(72), Todo));

        NewTask(campusApp, "Tasarım", "Profil sayfası düzenleme",
            "Profil fotoğrafı ve bölüm bilgisi alanları.", 8,
            ("elif", InHours(96), Doing));

        NewTask(campusApp, "Geliştirme", "API bağlantı katmanı",
            "Uygulamanın sunucuyla konuşan ortak servis sınıfı.", 20,
            ("mehmet", DaysAgo(5), Done),
            ("ayse", DaysAgo(5), Done));

        // Admin'e de bir görev: onun "Görevlerim" panosu boş görünmesin
        if (admin != null)
        {
            NewTask(campusApp, "Geliştirme", "Uygulama içi arama özelliği",
                "Duyuru ve derslerde Türkçe karakter duyarsız arama.", 2,
                ("ayse", InHours(240), Todo),
                ("admin", InHours(288), Todo));
        }
        else
        {
            NewTask(campusApp, "Geliştirme", "Uygulama içi arama özelliği",
                "Duyuru ve derslerde Türkçe karakter duyarsız arama.", 2,
                ("ayse", InHours(240), Todo));
        }

        // --- Yemekhane Menü Uygulaması ---
        NewTask(menuApp, "Dokümantasyon", "Menü veri modelinin çıkarılması",
            "Yemek, kalori ve alerjen tablolarının belirlenmesi.", 9,
            ("can", DaysAgo(3), Done));

        var menuScreen = NewTask(menuApp, "Tasarım", "Günlük menü ekranı",
            "Öğle ve akşam yemeklerinin kart görünümü.", 5,
            ("elif", InHours(20), Doing));
        AddComment(menuScreen, "elif", 15, "İlk taslağı yükledim, renkleri kontrol eder misiniz?");
        AddComment(menuScreen, "ayse", 8, "Güzel olmuş, başlık yazı tipini biraz büyütelim.");

        NewTask(menuApp, "Geliştirme", "Alerjen bilgisi gösterimi",
            "Gluten, süt ve kuruyemiş uyarı simgeleri.", 3,
            ("mehmet", InHours(168), Todo),
            ("can", InHours(168), Todo));

        NewTask(menuApp, "Dokümantasyon", "Kullanım kılavuzu",
            "Uygulamanın ekran görüntülü kısa kılavuzu.", 1,
            ("ayse", InHours(336), Todo));

        // --- Kurumsal Web Sitesi Yenileme ---
        NewTask(website, "Tasarım", "Ana sayfa yeni tasarımı",
            "Yeni renk paleti ve kahraman (hero) alanı.", 30,
            ("selin", DaysAgo(20), Done));

        var formBug = NewTask(website, "Hata", "İletişim formu doğrulama hatası",
            "Telefon alanında boşluk olunca form gönderilmiyor.", 7,
            ("burak", InHours(-30), Doing));
        AddComment(formBug, "burak", 60, "Telefon numarası alanında boşluk girilince form gönderilmiyor.");
        AddComment(formBug, "mehmet", 50, "Öncelikli bakalım, müşteri şikâyet etti.");

        var migrateTask = NewTask(website, "Geliştirme", "Ürün sayfalarının taşınması",
            "Eski sitedeki ürün sayfalarının yeni yapıya aktarılması.", 15,
            ("ayse", InHours(72), Doing),
            ("burak", InHours(144), Todo));
        AddComment(migrateTask, "ayse", 70, "Eski sayfaların adres listesini çıkardım.");

        NewTask(website, "SEO", "Görsellerin sıkıştırılması",
            "Sayfa açılış hızı için görsellerin WebP'ye çevrilmesi.", 6,
            ("selin", InHours(12), Todo));

        NewTask(website, "SEO", "Site haritası oluşturma",
            "Arama motorları için sitemap.xml dosyası.", 3,
            ("burak", InHours(216), Todo));

        NewTask(website, "Hata", "Mobil menü düzeltmesi",
            "Küçük ekranlarda menü butonu açılmıyordu.", 11,
            ("ayse", DaysAgo(4), Done));

        // --- Bahar Şenliği Tanıtım Kampanyası ---
        var instaTask = NewTask(campaign, "Sosyal Medya", "Instagram paylaşım takvimi",
            "Şenliğe kadar olan paylaşımların planı.", 4,
            ("burak", InHours(48), Doing));
        AddComment(instaTask, "burak", 30, "Haftada 3 paylaşım planladım.");
        AddComment(instaTask, "selin", 20, "Hikâye paylaşımlarını da ekleyelim.");

        var posterTask = NewTask(campaign, "İçerik", "Afiş metinlerinin yazılması",
            "Ana afiş ve broşür metinleri.", 5,
            ("elif", InHours(-20), Todo),
            ("selin", DaysAgo(2), Done));
        AddComment(posterTask, "elif", 18, "Sloganı ikiye indirdim, onay bekliyorum.");

        NewTask(campaign, "Etkinlik", "Sahne ve ses firmasıyla görüşme",
            "Fiyat teklifi ve teknik ihtiyaç listesi.", 2,
            ("selin", InHours(120), Todo));

        NewTask(campaign, "İçerik", "Gönüllü öğrenci başvuru formu",
            "Gönüllü öğrencilerin başvuracağı çevrim içi form.", 1,
            ("burak", InHours(360), Todo),
            ("elif", InHours(360), Todo));

        // ---------- 6) Kaydet ----------
        // Ekipleri eklemek yeterli: EF bağlı üyelikleri, projeleri, kategorileri,
        // görevleri, atamaları ve yorumları da birlikte ekler.
        // TEK SaveChanges = TEK transaction: ya hepsi eklenir ya hiçbiri.
        context.Teams.AddRange(mobileTeam, webTeam, marketingTeam);
        await context.SaveChangesAsync();

        logger.LogInformation(
            "Örnek veri eklendi: {Users} kullanıcı, 3 ekip, 4 proje, {Tasks} görev.",
            users.Count,
            mobileTeam.Projects.Concat(webTeam.Projects).Concat(marketingTeam.Projects).Sum(p => p.Tasks.Count));
    }
}
