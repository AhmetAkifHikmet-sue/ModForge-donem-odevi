# Kural 5: Arayüz (UI) ve Test Standartları

- **Tip Güvenliği:** Frontend tarafında `any`, `@ts-ignore` ve `dangerouslySetInnerHTML` kullanılamaz.
- **API İletişimi:** Frontend doğrudan veritabanına değil, yalnızca `web/src/lib/api/` üzerinden RESTful API'ye bağlanır.
- **Responsive & 4 Durum:** Tüm sayfalar masaüstü ve mobilde taşmasız çalışmalı; `Loading`, `Empty`, `Error` ve `Success` durumlarını kapsamalıdır.
- **Test Kapısı:** Backend değişiklikleri `dotnet test ModForge.slnx`, frontend değişiklikleri `npm.cmd run lint`, `npm.cmd run test` ve `npm.cmd run build` ile doğrulanmadan tamamlanmış sayılmaz.
