---
name: moduler-monolit-tasarim
description: ModForge Modüler Monolit mimarisinde modül sınırlarını çizme, schema-per-module DbContext tasarlama, record DTO sözleşmeleri ve Result<T> kontratları oluşturma yeteneği.
---

# Modüler Monolit Tasarım Yeteneği

## Uygulama Adımları
1. **Modül İzolasyonu:** Her modül (`Games`, `Mods`, `Releases`, `Collections`, `Social`, `Messaging`, `Moderation`, `CreatorStudio`, `GameClient` vb.) yalnızca `ModForge.SharedKernel` ve `ModForge.Platform` katmanlarına referans verebilir; diğer iş modüllerinin `Infrastructure` veya `Domain` katmanına doğrudan referans veremez.
2. **İç Katman Yapısı:**
   - `Domain`: Entity, ValueObject, Enum ve domain kuralları.
   - `Application`: Servis arayüzleri (`I*Service`), `record` Request/Response DTO'ları, `Result<T>` dönüşleri.
   - `Infrastructure`: Modüle özel `DbContext` (`HasDefaultSchema("<modul>")`), EF Core konfigürasyonları, dış servis adaptörleri.
   - `Endpoints`: Minimal API route tanımları ve OpenAPI metadata.
3. **Sözleşme Tasarımı:** Veritabanı entity'leri asla endpoint'lerden doğrudan döndürülmez; her endpoint `record` DTO + `ProblemDetails` döner.
