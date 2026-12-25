# PROMPTS.md — Yapay Zeka Geliştirme Süreci ve Prompt Kayıtları

Bu dosya, **ModForge** dönem projesinin geliştirilme sürecinde kullanılan temel promptları, Antigravity slash komutlarını, üretilen çıktıları ve tarafımızca yapılan manuel doğrulama/düzenlemeleri belgeler.

---

## Kullanılan Antigravity Slash Komutları
1. `/grill-me` — Mimari modüller, oyun/mod gereksinimleri ve teknik kapsam kararlarını netleştirmek için.
2. `/plan` — Çoklu modüllü geliştirme ve dönem projesi gereksinimleri için adım adım uygulama planı çıkarmak için.
3. `/goal` — Uzun soluklu uçtan uca geliştirme, taşınabilir SQLite denetim/aktivite takibi, EF Core migration üretimi ve doğrulama döngüsünü kesintisiz tamamlamak için.
4. `/swarm` — Paralel ajan orkestrasyonu ve arayüz/oynanabilirlik iyileştirmeleri için.
5. `/compact` — Uzun geliştirme oturumunda bağlamı temiz tutup sonraki adımlara kayıpsız geçmek için.

---

## Kritik Prompt Kayıtları

### Prompt 1 — İlk Modül ve Mimari Netleştirme (`/grill-me`)
> **Prompt:**  
> `/grill-me bir oyunlar için mod kurma sayfası(nexus mods) gibi bir yazılım geliştireceğim bu sayfanın tüm yazılımsal ihtiyaclarına cevap verecek özelliklerine sahip olmalı. planlama aşamasına geçmeden önce olması gereken modüllerine karar ver ve bana bu kararlarını onaylamam için sor`
- **Üretilen Çıktı:** Identity, Games, Mods, Files, Search, ModManagerApi (`nxm://`), Moderation, CreatorStudio, Notifications, Community, Collections, Forum ve Monetization modüllerinin kapsamı belirlendi.
- **Manuel Müdahale / Doğrulama:** Kullanıcı onayı ile bağımsız SQLite/PostgreSQL adaptör seçimi ve modül bazlı NetArchTest sınırları netleştirildi.

### Prompt 2 — Proje Planı ve Geliştirme Orkestrasyonu (`/plan` + `/goal`)
> **Prompt:**  
> `/plan hazırladığın iş akışına uygun proje geliştirme planını hazırla`  
> `/goal @yonetici.md Projeyi geliştirmeye başla`
- **Üretilen Çıktı:** `ModForge.slnx` çözüm yapısı (`SharedKernel`, `Platform`, 13 modül, `Host.Api`), Next.js 16 + Bootstrap 5 arayüz, Docker/Standalone profilleri ve 3 test projesi (`ArchitectureTests`, `UnitTests`, `IntegrationTests`) oluşturuldu.
- **Manuel Müdahale / Doğrulama:** İlk çalıştırmada SQLite `DateTimeOffset` sıralama kısıtı tespit edilip `ValueConverter<DateTimeOffset, long>` ile çözüldü.

### Prompt 3 — Gerçek Oyun Kataloğu, Sürümler, Yorumlar ve Demo Giriş
> **Prompt:**  
> `modların dosyalar kısmına her mod için 6 ayrı sürüm ekle ve her moda 10 adet kötü/iyi yorum ekle`  
> `popüler online/story gameleri de bul ve bunların modlarını eklemeni istiyorum ... giriş ekranına kullanıcı giriş bilgilerini yaz şimdilik (admin için de geçerli)`
- **Üretilen Çıktı:** 22 oyun ve 78 mod (sürüm arşivleri, SHA-256 checksum, `.zip` önizleme, bağımlılıklar ve 10'ar puanlı inceleme) ile yalnızca `Development` ortamında aktif `/api/v1/auth/dev-demo-accounts` giriş yardımcısı eklendi.
- **Manuel Müdahale / Doğrulama:** Üretim güvenliği gereği demo şifreleri C#/TypeScript kaynak koduna değil yalnızca `appsettings.Development.json` içine yerleştirildi.

### Prompt 4 — Ödev Yönergesi Uyumluluğu, Taşınabilir SQLite Aktivite/Audit Sistemi ve Code-First Migration (`/goal`)
> **Prompt:**  
> `/goal kendin yapabildiklerini yap daha iyi hale getir api için (veri tabanı) taşınabilir olan lightSQL vardı galiba onu kullanabilirsin burada işte kim ne alım yapmış, ne zaman oturum açmış ve ne gibi değişiklikler yapmış onlar tutulmalı geri kalanını eksiksiz tamamla daha iyi hale getir`
- **Üretilen Çıktı:**
  - `ModForge.SharedKernel` içine `IActivityAuditService`, `ModForge.Platform` içine `PlatformActivityAuditService` (`activity_audit_logs` tablosu) eklendi; tüm oturum açma/başarısız giriş, satın alma/iade/indirme ve oyun/mod/kullanıcı değişiklik olayları taşınabilir SQLite veritabanına işlendi.
  - `/api/v1/audit/logs`, `/api/v1/audit/summary`, `/api/v1/audit/my-activity` ve `/api/v1/audit/export/csv` REST uç noktaları eklendi.
  - Yönetim paneline (`/[locale]/admin/moderation`) ve kullanıcı profiline (`/[locale]/profile/activity`) filtreli aktivite & CSV dışa aktarma ekranları eklendi.
  - `PlatformDbContext` ve tüm 12 iş modülü için `dotnet ef migrations add InitialCreate` ile Code-First EF Core Migration dosyaları üretildi.
  - `AGENTS.md`, 5 özgün ajan (1 yönetici + 1 salt okunur denetçi dahil 4 uzman), 5 `SKILL.md`, 5 kural `.md`, `LICENSE`, `docs/architecture-and-er.md` (Mermaid ER), `docs/api-collection.json` ve `README.md` tamamlandı.
- **Manuel Müdahale / Doğrulama:** `dotnet build` (0 uyarı, 0 hata), tüm `ArchitectureTests`, `UnitTests` ve `IntegrationTests` koşuldu; `npm run lint`, `npm run test`, `npm run build` doğrulandı.
