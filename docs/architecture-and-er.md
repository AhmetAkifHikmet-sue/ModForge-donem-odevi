# ModForge — Mimari ve Veritabanı (ER) Diyagramı

## 1. Modüler Monolit Mimari Özeti

ModForge, tek bir dağıtılabilir API sürecinde çalışan **13 izole iş modülü**, ortak çekirdek (`ModForge.SharedKernel`), altyapı katmanı (`ModForge.Platform`) ve HTTP/SignalR sunucusundan (`ModForge.Host.Api`) oluşur:

- **SharedKernel:** `Entity`, `Result<T>`, `Error`, `PagedRequest/PagedResponse`, `IClock`, `ICurrentUser`, `IActivityAuditService`. Harici ORM/framework bağımlılığı yoktur.
- **Platform:** `PlatformDbContext` (Outbox, EmailOutbox, `ActivityAuditLog`), `LocalDiskStorageService` / `S3ObjectStorageService`, `StubDevVirusScanner` / `ClamAvVirusScanner`, `HmacSigner`, `JsonLocalizer`, Hangfire arka plan işleri ve Code-First SQLite/PostgreSQL adaptörü.
- **İş Modülleri (13 Modül):** `Identity`, `Games`, `Mods`, `Files`, `Search`, `ModManagerApi`, `Moderation`, `CreatorStudio`, `Notifications`, `Community`, `Collections`, `Forum`, `Monetization`.

Her modül kendi `DbContext`'ine, Code-First Migration geçmişine (`__EFMigrationsHistory_<modul>`) ve PostgreSQL modunda ayrı veritabanı şemasına sahiptir. Yerel/taşınabilir kurulumlarda tüm tablolar tek bir **SQLite WAL** dosyasında (`App_Data/modforge.db`) yönetilir.

---

## 2. Veritabanı İlişki (ER) Diyagramı

### Görsel ER Diyagramı
![ModForge Veritabanı ER Diyagramı](er-diagram.png)

### Mermaid Şeması
```mermaid
erDiagram
    APPLICATION_USER ||--o{ MOD : "yayinlar"
    APPLICATION_USER ||--o{ ORDER : "satin alir"
    APPLICATION_USER ||--o{ USER_LIBRARY : "sahip olur"
    APPLICATION_USER ||--o{ ACTIVITY_AUDIT_LOG : "uretiir (oturum / alim / degisiklik)"
    APPLICATION_USER ||--o{ MOD_COLLECTION : "olusturur"
    APPLICATION_USER ||--o{ MOD_COMMENT : "yazar"

    GAME ||--o{ GAME_CATEGORY : "icerir"
    GAME ||--o{ GAME_VERSION : "sahiptir"
    GAME ||--o{ MOD : "barindirir"

    MOD ||--o{ MOD_FILE : "surum dosyasi"
    MOD ||--o{ MOD_DEPENDENCY : "gereksinim"
    MOD ||--o{ MOD_COMMENT : "yorum/puan"
    MOD ||--o{ ORDER_ITEM : "satis kalemi"

    ORDER ||--|{ ORDER_ITEM : "icerir"
    ORDER ||--o{ USER_LIBRARY : "lisans verir"

    APPLICATION_USER {
        uuid Id PK
        string UserName
        string Email
        string DisplayName
        bool IsActive
        bool IsBanned
        bool IsTwoFactorConfigured
    }

    ACTIVITY_AUDIT_LOG {
        uuid Id PK
        int Category "1=Auth, 2=Purchase, 3=Change, 4=Download, 5=Moderation"
        string Action
        uuid ActorUserId FK
        string ActorUserName
        string TargetType
        string TargetId
        string TargetTitle
        string Summary
        long AmountCents
        bool IsSuccess
        string ClientIp
        datetime OccurredAtUtc
    }

    GAME {
        uuid Id PK
        string Slug UK
        string Name
        string Genre
        int ReleaseYear
        bool IsActive
    }

    MOD {
        uuid Id PK
        uuid GameId FK
        uuid PrimaryAuthorId FK
        string Slug
        string Title
        string CurrentVersion
        bool IsPaid
        long PriceCents
        double AverageRating
        long TotalDownloads
    }

    MOD_FILE {
        uuid Id PK
        uuid ModId FK
        string FileName
        string Version
        long FileSizeBytes
        string Sha256Hex
        int ScanStatus
    }

    ORDER {
        uuid Id PK
        uuid UserId FK
        string OrderNumber UK
        int Status
        long TotalCents
        string Currency
        datetime PaidAtUtc
        datetime RefundedAtUtc
    }

    ORDER_ITEM {
        uuid Id PK
        uuid OrderId FK
        uuid ReferenceId
        string TitleSnapshot
        long NetPriceCents
        long CreatorShareCents
    }

    USER_LIBRARY {
        uuid Id PK
        uuid UserId FK
        uuid ModId FK
        uuid OrderId FK
        bool IsRevoked
    }
```
