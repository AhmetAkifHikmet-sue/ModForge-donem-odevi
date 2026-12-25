# Kural 1: C# 14 & .NET 10 Kod Standartları

- **Dil Özellikleri:** `file-scoped namespaces`, `primary constructors`, `records`, `collection expressions` ve `nullable reference types` kullan.
- **İsimlendirme:** Sınıflar/Metotlar/Özellikler `PascalCase`, arayüzler `I` önekiyle `PascalCase`, parametre ve yerel değişkenler `camelCase`, private alanlar `_camelCase`, asenkron metotlar `Async` sonekli olmalıdır.
- **Guard Clauses:** Derin `if-else` iç içe geçmelerinden kaçın; null ve geçersiz durumları `ArgumentNullException.ThrowIfNull(...)` veya erken dönüş (`return`) ile metodun başında ele al.
- **Sabitler:** Magic string ve magic number kullanma; `const`, `enum` veya `static readonly` tanımla.
- **Uyarı Politikası:** `TreatWarningsAsErrors` aktiftir; `#pragma warning disable` kullanılmaz.
