# Kural 4: Güvenlik, Yetkilendirme ve Konfigürasyon

- **Gizli Bilgi Yasağı:** Connection string, JWT signing key, API anahtarı veya kullanıcı şifreleri C#/TypeScript koduna ve üretim yapılandırmalarına gömülemez; `IConfiguration` / `IOptions<T>` ve `.env.example` / `appsettings.example.json` şablonları kullanılır.
- **Yetkilendirme:** Hassas API uç noktaları rol tabanlı (`Admin`, `Moderator`, `User`) yetkilendirme ile korunur.
- **Girdi & SQL Güvenliği:** Tüm kullanıcı girdileri doğrulanır; SQL sorgularında string birleştirme yapılamaz.
- **Dosya Güvenliği:** Yüklenen mod arşivleri boyut, uzantı ve `IVirusScanner` taramasından geçirilmeden yayımlanamaz.
