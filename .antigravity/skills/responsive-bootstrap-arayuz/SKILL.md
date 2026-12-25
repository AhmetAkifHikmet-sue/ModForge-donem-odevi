---
name: responsive-bootstrap-arayuz
description: Next.js 16 App Router, TypeScript Strict, Bootstrap 5 ve TR/EN çoklu dil desteğiyle mobil uyumlu, erişilebilir ve 4 durumlu (Loading/Empty/Error/Success) arayüz geliştirme yeteneği.
---

# Responsive Bootstrap 5 Arayüz Yeteneği

## Uygulama Adımları
1. **Mobil Öncelikli Tasarım:** Bootstrap 5 grid (`row`, `col-12 col-md-6 col-lg-4`), `table-responsive` ve esnek kart yapılarıyla 375px mobil ve 1440px masaüstü ekranlarda sıfır yatay taşma sağla.
2. **4 Durum Yönetimi:** Veri çeken her sayfa ve bileşende `Loading` (skeleton/spinner), `Empty` (anlamlı boş durum mesajı), `Error` (`ProblemDetails` destekli yeniden dene butonu) ve `Success` durumlarını eksiksiz uygula.
3. **Tip Güvenliği & API İzolasyonu:** Tüm API çağrılarını `web/src/lib/api/` üzerinden yap; `any`, `@ts-ignore` ve `dangerouslySetInnerHTML` kullanma.
4. **Erişilebilirlik (a11y) & i18n:** Form etiketleri (`htmlFor`), `aria-label`, görünür `:focus-visible` halkası ve hem `tr.json` hem `en.json` çevirilerini ekle.
