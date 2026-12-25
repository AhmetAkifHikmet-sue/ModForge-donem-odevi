---
name: identity-guvenlik-ve-dosya-akisi
description: ASP.NET Core Identity, JWT doğrulama, rol tabanlı yetkilendirme (Admin/Moderator/User), gizli bilgi koruması ve güvenli mod dosyası/virüs tarama akışı yeteneği.
---

# Identity, Güvenlik ve Dosya Akışı Yeteneği

## Uygulama Adımları
1. **Kimlik ve Roller:** `Register`, `Login`, `Refresh/Logout` ve rol tabanlı (`Admin`, `Moderator`, `User`) endpoint politikalarını (`RequireAuthorization`) doğrula.
2. **Gizli Bilgi Hijyeni:** JWT anahtarı, bağlantı dizesi ve seed parolalarını kodda veya üretim ayarlarında tutma; `IConfiguration`, `IOptions<T>` ve `.env.example` / `appsettings.example.json` şablonlarını kullan.
3. **Dosya ve Virüs Tarama:** Mod sürüm yüklemelerinde uzantı, boyut sınırı, SHA-256 checksum doğrulaması ve `IVirusScanner` (`StubDevVirusScanner` / `ClamAV`) taramasını zorunlu tut.
4. **Doğrulama:** Tüm kullanıcı girdilerini `FluentValidation` veya DataAnnotations ile doğrula; SQL sorgularında asla string birleştirme yapma.
