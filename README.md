# ModForge — Oyun Modlama, Sürümleme, Ticaret ve Topluluk Platformu

> **Canlı Demo Linki (Frontend):** https://mod-forge-donem-odevi.vercel.app  
> **Canlı API / Swagger (OpenAPI) Linki:** https://modforge-api.onrender.com/docs *(OpenAPI JSON: https://modforge-api.onrender.com/openapi/v1.json)*  
> **Demo Video (60–90 sn):** https://drive.google.com/file/d/1YNMSy4q9M4kiugMFflDY1WdYeCBUlrqh/view?usp=sharing

---

## Demo Giriş Hesapları (Canlı & Değerlendirme)

Canlı uygulama üzerinde farklı kullanıcı rollerini doğrudan test etmek için aşağıdaki hazır hesapları kullanabilirsiniz *(not: **Admin** hesabı güvenlik gereği yalnızca izole Admin Portalı üzerinden giriş kabul eder)*:

| Rol | E-posta | Kullanıcı Adı | Şifre | Giriş Adresi |
| :--- | :--- | :--- | :--- | :--- |
| **Kullanıcı (`Member`)** | `player@modforge.local` | `player_demo` | `Player123!` | https://mod-forge-donem-odevi.vercel.app/tr/auth/login |
| **Creator (`ModAuthor`)** | `creator@modforge.local` | `creator_demo` | `Author123!` | https://mod-forge-donem-odevi.vercel.app/tr/auth/login |
| **Admin (`Admin`)** | `admin@modforge.local` | `modforge_admin` | `Admin123!` | https://mod-forge-donem-odevi.vercel.app/tr/auth/admin-login |

> Ayrıca kendi kullanıcınızı oluşturmak için [Kayıt Ol](https://mod-forge-donem-odevi.vercel.app/tr/auth/register) sayfasını kullanabilir, Creator Studio üzerinden ilk modunuzu yayınlayarak otomatik `ModAuthor` rolü alabilirsiniz.

---

## Proje Özeti

**ModForge**, Nexus Mods benzeri; çoklu oyun destekli mod keşfi, çoklu sürüm arşivi yönetimi, bağımlılık/çakışma kontrolü, koleksiyon ve load-order dışa aktarımı (`JSON`/`TXT`), `nxm://` mod yöneticisi protokolü, ücretli mod/paket satışı, moderasyon ve **taşınabilir SQLite tabanlı kapsamlı Aktivite & Denetim (Audit) Takibi** sunan tam yığın (Full-Stack) bir yazılım platformudur.

### Temel Özellikler
- **13 Modüllü Clean / Modüler Monolit Mimari (C# 14 / .NET 10):** `Identity`, `Games`, `Mods`, `Files`, `Search`, `ModManagerApi`, `Moderation`, `CreatorStudio`, `Notifications`, `Community`, `Collections`, `Forum`, `Monetization` + `SharedKernel` & `Platform`.
- **Taşınabilir SQLite (WAL) & Code-First Migrations:** Tüm 13 modül ve platform çekirdeği için ayrı EF Core Code-First Migration geçmişi (`__EFMigrationsHistory_<modul>`) ve bulut ortamı için PostgreSQL 17 desteği.
- **Kapsamlı Aktivite ve Denetim Günlüğü (`/api/v1/audit/*`):**
  - **Oturum Takibi:** Kimin ne zaman oturum açtığı, başarısız/yasaklı giriş denemeleri, kayıt ve IP/tarayıcı bilgisi.
  - **Alım & İndirme Takibi:** Kimin hangi modu/paketi satın aldığı, promo indirimleri, iadeler ve dosya indirmeleri.
  - **Değişiklik Takibi:** Oyun, mod, dosya sürümü ve kullanıcı profilleri üzerindeki oluşturma, güncelleme ve silme kayıtları + Admin CSV dışa aktarımı.
- **Kimlik Doğrulama & Güvenlik:** ASP.NET Core Identity, JWT + Refresh Token, TOTP 2FA, API Anahtarı (`mf_*`), `Admin` / `Moderator` / `ModAuthor` / `Member` rol politikaları, SHA-256 checksum ve EICAR/ClamAV virüs taraması.
- **Web & Mobil Uyumlu Arayüz (Next.js 16 + TypeScript + Bootstrap 5):** Masaüstü ve mobil öncelikli responsive tasarım, koyu/açık tema, `TR`/`EN` çoklu dil, gerçek zamanlı SignalR bildirimleri ve `Loading`/`Empty`/`Error`/`Success` durumları.

---

## Mimari & Veritabanı Diyagramı

- Çoklu ajan orkestrasyonu ve kurallar: [AGENTS.md](AGENTS.md) · `.antigravity/agents/` · `.antigravity/skills/` · `.antigravity/rules/`
- Katman mimarisi ve **ER Diyagramı (Görsel + Mermaid):** [docs/er-diagram.png](docs/er-diagram.png) · [docs/architecture-and-er.md](docs/architecture-and-er.md)
- Postman API Koleksiyonu: [docs/api-collection.json](docs/api-collection.json)
- Canlı Yayın Rehberi: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md)

---

## Kullanılan Teknolojiler ve Yapay Zeka Araçları
- **Backend:** C# 14, .NET 10, ASP.NET Core Minimal API, EF Core 10 (SQLite & PostgreSQL), ASP.NET Core Identity, JWT, SignalR, Hangfire, Serilog, OpenTelemetry, Scalar/OpenAPI, xUnit, NetArchTest, NSubstitute.
- **Frontend:** Next.js 16 (App Router), React 19, TypeScript Strict, Bootstrap 5, Bootstrap Icons, Vitest.
- **Yapay Zeka Araçları:** Google Antigravity IDE (`/grill-me`, `/plan`, `/goal`, `/swarm`, `/compact` ve özel çoklu ajan orkestrasyonu).

---

## Yerel Kurulum ve Çalıştırma

> Yerel kurulum için tek bir SQLite dosyası (`App_Data/modforge.db`) yeterlidir; Docker zorunlu değildir. Gizli ayarlar için [appsettings.example.json](src/ModForge.Host.Api/appsettings.example.json) ve [.env.example](.env.example) şablonlarını inceleyin.

### 1. Backend API (.NET 10)
```powershell
Copy-Item src/ModForge.Host.Api/appsettings.example.json src/ModForge.Host.Api/appsettings.Development.json
# İsteğe bağlı olarak appsettings.Development.json içindeki Seed parolalarını belirleyin
dotnet build ModForge.slnx -c Debug
dotnet test ModForge.slnx --no-build
dotnet run --project src/ModForge.Host.Api --urls http://localhost:5080
```
- OpenAPI / Scalar Dokümantasyonu: `http://localhost:5080/docs`
- Sağlık Kontrolü: `http://localhost:5080/health`

### 2. Frontend Web (Next.js 16)
```powershell
Push-Location web
npm.cmd install
npm.cmd run lint
npm.cmd run test
npm.cmd run build
npm.cmd run dev
Pop-Location
```
- Arayüz: `http://localhost:3000/tr` (İngilizce: `http://localhost:3000/en`)
- Geliştirme ortamında `/tr/auth/login` ve `/tr/auth/admin-login` sayfalarında tek tıkla doldurulabilir test hesapları mevcuttur.

---

## Ödeme ve Tek Tık Test Kartı Kullanımı

- Ücretli modlar, indirimli Mod Paketleri ve **Premium abonelik planı** (`/tr/plans`) **Sepete Ekle** ile sepete eklenebilir veya **Satın Al** butonuyla doğrudan ödeme penceresine taşınabilir.
- **Güvenli Ödeme** penceresinde bulunan **Tek tık test kartı (`VISA`, `MASTERCARD`, `TROY`)** butonlarından birine tıklandığında kart üzerindeki isim, Luhn algoritması doğrulamasından geçen geçerli test kart numarası, son kullanma tarihi ve CVV bilgileri form alanlarına otomatik olarak eklenir.
- Ödeme ekranında örnek kupon kodları (`MOD10`, `HOSGELDIN25`) tek tıkla uygulanabilir ve işlem `Idempotency-Key` korumasıyla tamamlanarak fatura/abonelik durumu hesabınıza işlenir.

---

## Ekran Görüntüleri (`assets/`)

Masaüstü (`1440×900`) ve mobil (`390×844`) gerçek uygulama ekran görüntüleri `assets/` klasöründedir:

| Bölüm | Masaüstü (`1440×900`) | Mobil (`390×844`) |
| :--- | :--- | :--- |
| **Ana Sayfa** | ![Ana Sayfa Masaüstü](assets/desktop-screenshot.png) | ![Ana Sayfa Mobil](assets/mobile-screenshot.png) |
| **Keşfet & Filtreleme** | ![Keşfet Masaüstü](assets/desktop-discover.png) | ![Keşfet Mobil](assets/mobile-discover.png) |
| **Koleksiyonlar** | ![Koleksiyonlar Masaüstü](assets/desktop-collections.png) | ![Koleksiyonlar Mobil](assets/mobile-collections.png) |
| **İndirimli Mod Paketleri** | ![Mod Paketleri Masaüstü](assets/desktop-modpacks.png) | ![Mod Paketleri Mobil](assets/mobile-modpacks.png) |
| **Planlar & Premium Kotalar** | ![Planlar Masaüstü](assets/desktop-plans.png) | ![Planlar Mobil](assets/mobile-plans.png) |
| **Güvenli Ödeme (Tek Tık Test Kartı)** | ![Ödeme Ekranı Masaüstü](assets/desktop-checkout.png) | ![Ödeme Ekranı Mobil](assets/mobile-checkout.png) |

---

## Yapay Zeka Kullanım Beyanı

Bu proje **Google Antigravity IDE** üzerinde tanımlanan `modforge-orkestrator`, `modforge-mimari`, `modforge-backend`, `modforge-arayuz` ve salt okunur `modforge-denetci` çoklu ajan yapısıyla, katman kurallarına bağlı kalınarak geliştirilmiştir. Yapay zeka tarafından üretilen tüm mimari katmanlar, Code-First EF Core migration dosyaları, SQLite aktivite/denetim servisi ve arayüz bileşenleri otomatik mimari/birim/entegrasyon testleri ve üretim derleme kontrolleriyle manuel olarak doğrulanıp düzenlenmiştir.

---

## Lisans

Bu proje [MIT Lisansı](LICENSE) ile lisanslanmıştır.
