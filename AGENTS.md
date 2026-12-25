# ModForge — Yapay Zeka Destekli Çoklu Ajan Orkestrasyonu (`AGENTS.md`)

Bu dosya, **ModForge** (Nexus Mods benzeri çoklu oyun mod platformu) projesinin mimarisini, derleme/çalıştırma komutlarını ve çoklu ajan çalışma düzenini tanımlar.

## 1. Proje Mimarisi
- **Backend (C# 14 / .NET 10):** Modüler Monolit mimari (`src/` altında `ModForge.SharedKernel`, `ModForge.Platform`, `ModForge.Host.Api` ve 13 bağımsız iş modülü: `Identity`, `Games`, `Mods`, `Releases`, `Collections`, `Social`, `Messaging`, `Moderation`, `Analytics`, `Notifications`, `Search`, `CreatorStudio`, `GameClient`).
- **Frontend:** Next.js 16 (App Router) + TypeScript Strict + Bootstrap 5 (`web/`), `TR` ve `EN` çoklu dil desteği.
- **Veri & Adaptörler:** Geliştirme ortamında `SQLite` + `LocalDiskStorage` + `DatabaseFallback` arama + `StubDevVirusScanner`; canlı ortamda `PostgreSQL` + `MinIO/S3` + `Meilisearch` + `ClamAV`.

## 2. Derleme, Test ve Çalıştırma Komutları
```powershell
# Backend derleme ve testler
dotnet build ModForge.slnx -c Debug
dotnet test ModForge.slnx --no-build

# Backend API başlatma (http://localhost:5080, OpenAPI: /docs)
dotnet run --project src/ModForge.Host.Api --urls http://localhost:5080

# Frontend doğrulama ve geliştirme sunucusu (http://localhost:3000)
Push-Location web
npm.cmd run lint
npm.cmd run test
npm.cmd run build
npm.cmd run dev
Pop-Location
```

## 3. Çoklu Ajan Orkestrasyonu
Her yeni özellik veya hata düzeltme isteği tek bir sohbet yerine aşağıdaki **1 Yönetici + 4 Uzman Ajan** hattından geçirilir:

1. **`modforge-orkestrator` (Yönetici):** İsteği analiz eder, etki alanını (modül/frontend) belirler ve görevleri paralel veya sıralı olarak uzman ajanlara dağıtır. Doğrudan ürün kodu yazmaz.
2. **`modforge-mimari` (Mimari):** Modül sınırlarını, `record` DTO sözleşmelerini, EF Core şema/migration planını ve DI bağımlılıklarını tasarlar.
3. **`modforge-backend` (Backend & Veri):** C# 14 / .NET 10 endpoint'lerini, servis/repository katmanını, Identity/güvenlik kontrollerini ve xUnit testlerini yazar.
4. **`modforge-arayuz` (Frontend & Erişilebilirlik):** Next.js App Router sayfalarını, TypeScript API istemcisini, Bootstrap 5 mobil uyumlu arayüzü ve `Loading/Empty/Error/Success` durumlarını geliştirir.
5. **`modforge-denetci` (Salt Okunur Denetçi):** Kod yazmaz; yalnızca okuma ve test/build komutlarıyla SOLID, mimari sınırlar, güvenlik kuralları (`.antigravity/rules/*.md`) ve test kapsamını doğrular.

## 4. Kurallar ve Yetenekler
- **Kurallar:** `.antigravity/rules/` altında 5 kural dosyası (C# standartları, mimari/DTO, veritabanı/migration, güvenlik/konfigürasyon, arayüz/test).
- **Yetenekler:** `.antigravity/skills/` altında 5 modüler `SKILL.md` dosyası.
