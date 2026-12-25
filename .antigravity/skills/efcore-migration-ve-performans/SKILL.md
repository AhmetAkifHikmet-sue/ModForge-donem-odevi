---
name: efcore-migration-ve-performans
description: EF Core Code-First Migrations yönetimi, SQLite/PostgreSQL uyumlu sorgular, AsNoTracking() okuma optimizasyonu, N+1 önleme ve CancellationToken kullanımı yeteneği.
---

# EF Core Migration ve Performans Yeteneği

## Uygulama Adımları
1. **Code-First Migrations:** Şema değişikliklerinde `EnsureCreated` yerine modül `DbContext`'i için `dotnet ef migrations add` ile migration dosyası üret ve başlangıçta `Database.MigrateAsync(cancellationToken)` kullan.
2. **Okuma Sorguları:** Salt okuma (`GET` listeleme, detay, arama) sorgularında mutlaka `.AsNoTracking()` ve `Select(...)` projeksiyonu uygula.
3. **N+1 Önleme:** Döngü içinde veritabanı sorgusu çalıştırma; ilişkili verileri `Include` veya tekil toplu sorgu (`Contains` / `Join`) ile çek.
4. **Çift Sağlayıcı Uyumluluğu:** Geliştirmede SQLite, canlıda PostgreSQL 17 çalışacak şekilde `DateTimeOffset` sıralaması gibi sağlayıcı farklarını `ModelBuilder` dönüştürücüleriyle ele al.
5. **İptal Desteği:** Tüm `async` veritabanı metotlarına `CancellationToken cancellationToken = default` ekle ve `ToListAsync(cancellationToken)`, `SaveChangesAsync(cancellationToken)` çağrılarına ilet.
