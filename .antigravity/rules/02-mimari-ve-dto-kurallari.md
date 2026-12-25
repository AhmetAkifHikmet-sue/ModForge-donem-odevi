# Kural 2: Mimari Sınırlar, DTO ve Hata Yönetimi

- **Modül İzolasyonu:** İş modülleri başka bir modülün `Domain` veya `Infrastructure` katmanına doğrudan referans veremez; iletişim `ModForge.SharedKernel` sözleşmeleri üzerinden yapılır.
- **Endpoint Temizliği:** İş mantığı Minimal API endpoint'lerine yazılmaz; `Application` katmanı servislerine taşınır.
- **DTO Zorunluluğu:** Veritabanı entity sınıfları asla API dışına döndürülmez; `record` tabanlı Request/Response DTO'ları kullanılır.
- **Hata Yönetimi:** Beklenen iş kuralı hatalarında `Result<T>` ve `ProblemDetails` kullanılır; beklenmeyen hatalar `GlobalExceptionMiddleware` ile yakalanır. Boş `catch` bloğu yasaktır.
