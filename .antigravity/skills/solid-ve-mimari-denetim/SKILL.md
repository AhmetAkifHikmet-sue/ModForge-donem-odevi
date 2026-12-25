---
name: solid-ve-mimari-denetim
description: Salt okunur SOLID, Modüler Monolit sınırları, OWASP güvenliği, EF Core performansı ve build/test kapısı denetimi yeteneği.
---

# SOLID ve Mimari Denetim Yeteneği (Salt Okunur)

## Denetim Listesi
1. **SOLID & Sadelik:** Tek sorumluluk (SRP) ihlalleri, gereksiz soyutlama (over-engineering), endpoint içine sızmış iş mantığı ve eksik arayüz soyutlamalarını (DIP) kontrol et.
2. **Güvenlik & Gizli Bilgi:** Hardcoded şifre/token/connection string taraması yap; yetkisiz (anonymous) kalmış hassas endpoint'leri işaretle.
3. **Performans & EF Core:** `.Result`/`.Wait()`, eksik `CancellationToken`, `.AsNoTracking()` unutulmuş okuma sorguları ve döngü içi DB sorgularını yakala.
4. **Doğrulama Komutları:**
   - `dotnet build ModForge.slnx -c Debug` (0 uyarı, 0 hata)
   - `dotnet test ModForge.slnx --no-build` (tüm Unit, Integration, Architecture testleri geçmeli)
   - `web/` içinde `npm.cmd run lint`, `npm.cmd run test`, `npm.cmd run build`
5. **Çıktı Formatı:** Dosya düzenleme yapma; bulguları `[Kritik / Orta / Bilgi]`, dosya yolu ve satır numarasıyla raporla.
