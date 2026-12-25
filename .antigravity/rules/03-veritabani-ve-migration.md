# Kural 3: Veritabanı, Migration ve Asenkron Performans

- **Code-First Migrations:** Veritabanı şema değişiklikleri EF Core Code-First Migrations ile yönetilir ve migration dosyaları depoda tutulur.
- **Okuma Sorguları:** Yalnızca okuma yapılan EF Core sorgularında `.AsNoTracking()` zorunludur.
- **N+1 Yasağı:** Döngü içinde veritabanı sorgusu çalıştırılamaz.
- **Asenkron Disiplin:** `.Result`, `.Wait()` ve `.GetAwaiter().GetResult()` kesinlikle kullanılamaz. Tüm `async` metotlar son parametre olarak `CancellationToken cancellationToken = default` almalıdır.
