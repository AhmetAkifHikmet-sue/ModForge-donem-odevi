'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth, useCart, useCheckout } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { CartItem, ModPackDto } from '@/lib/api/contracts';
import { getDictionary } from '@/lib/i18n/dictionaries';

export default function ModPacksPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const dict = getDictionary(locale);
  const { user, showToast } = useAppAuth();
  const { addItem, hasItem, openCart, isModOwned } = useCart();
  const { openCheckout } = useCheckout();

  const [packs, setPacks] = useState<ModPackDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadPacks = useCallback(async (signal?: AbortSignal) => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<ModPackDto[]>(API_ROUTES.modpacks, { locale, skipAuth: true, signal });
      setPacks(Array.isArray(data) ? data : []);
    } catch (err) {
      if (err instanceof Error && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : isEn ? 'Could not load ModPacks.' : 'ModPaketleri yüklenemedi.');
    } finally {
      setIsLoading(false);
    }
  }, [locale, isEn]);

  useEffect(() => {
    const controller = new AbortController();
    void loadPacks(controller.signal);
    return () => controller.abort();
  }, [loadPacks]);

  const toCartItem = (pack: ModPackDto): CartItem => ({
    id: `pack-${pack.id}`,
    kind: 'modpack',
    modPackId: pack.id,
    title: pack.title,
    priceCents: pack.priceCents,
    thumbnailUrl: pack.thumbnailUrl,
  });

  const handleBuyPack = (pack: ModPackDto) => {
    if (!user) {
      showToast(isEn ? 'Sign in to buy a ModPack bundle.' : 'ModPaketi satın almak için giriş yapın.', 'warning');
      return;
    }
    openCheckout([toCartItem(pack)], { clearCartOnSuccess: false });
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-0">{isEn ? 'Discounted ModPacks' : 'İndirimli ModPaketleri'}</h1>
          <p className="small mf-muted mb-0">
            {isEn ? 'Curated multi-mod bundles with instant savings.' : 'Tek tıkla sahip olabileceğiniz indirimli çoklu mod paketleri.'}
          </p>
        </div>
        {user && (
          <Link href={`/${locale}/studio`} className="btn btn-outline-warning btn-sm">
            <i className="bi bi-plus-circle me-1" aria-hidden="true" />
            {isEn ? 'Create Bundle in Studio' : 'Stüdyoda Paket Oluştur'}
          </Link>
        )}
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadPacks()} />}

      {isLoading ? (
        <LoadingSkeleton rows={6} variant="cards" />
      ) : packs.length === 0 ? (
        <EmptyState
          title={isEn ? 'No ModPacks available' : 'Henüz ModPaketi bulunmuyor'}
          hint={isEn ? 'Creators can publish discounted bundles from Creator Studio.' : 'Üreticiler Stüdyo üzerinden indirimli paketler yayınlayabilir.'}
          icon="bi-boxes"
        />
      ) : (
        <div className="row g-3">
          {packs.map((pack) => {
            const bundleMods = pack.items ?? [];
            const originalPriceCents = bundleMods.reduce((sum, m) => sum + (m.priceCents ?? 0), 0);
            const isPackOwned = bundleMods.length > 0 && bundleMods.every((m) => isModOwned(m.modId));
            const cartItem = toCartItem(pack);
            const inCart = hasItem(cartItem.id);
            return (
              <div key={pack.id} className="col-12 col-md-6 col-xl-4">
                <article className="mf-surface mf-card-hover overflow-hidden h-100 d-flex flex-column">
                  <div className="mf-mod-thumb p-3 d-flex flex-column justify-content-between">
                    {pack.thumbnailUrl && (
                      <>
                        <img src={pack.thumbnailUrl} alt={pack.title} className="mf-media-cover" loading="lazy" />
                        <div className="mf-media-scrim" aria-hidden="true" />
                      </>
                    )}
                    <div className="mf-media-foreground d-flex justify-content-between align-items-start gap-2">
                      <span className="badge text-bg-dark bg-opacity-75">
                        {pack.gameSlug || (isEn ? 'Multi-Mod Bundle' : 'Mod Paketi')}
                      </span>
                      {pack.discountPercent > 0 && (
                        <span className="badge text-bg-success">-%{pack.discountPercent}</span>
                      )}
                    </div>
                  </div>
                  <div className="p-3 d-flex flex-column gap-2 flex-grow-1">
                    <h2 className="h5 mb-0">{pack.title}</h2>
                    <p className="small mf-muted mb-1">{pack.description}</p>
                    {bundleMods.length > 0 && (
                      <div className="mf-elevated p-2 small">
                        <div className="fw-semibold mb-1">{isEn ? `Includes ${bundleMods.length} mods:` : `${bundleMods.length} mod dahil:`}</div>
                        <ul className="mb-0 ps-3 mf-muted">
                          {bundleMods.slice(0, 4).map((m) => (
                            <li key={m.modId}>{m.title}</li>
                          ))}
                          {bundleMods.length > 4 && <li>+{bundleMods.length - 4} ...</li>}
                        </ul>
                      </div>
                    )}
                    <div className="mt-auto pt-3 border-top d-flex flex-column gap-2" style={{ borderColor: 'var(--mf-border)' }}>
                      <div className="d-flex justify-content-between align-items-baseline">
                        <div>
                          {originalPriceCents > pack.priceCents && (
                            <span className="small mf-muted text-decoration-line-through me-2">
                              {formatPrice(originalPriceCents, locale)}
                            </span>
                          )}
                          <span className="fs-5 fw-bold text-warning">{formatPrice(pack.priceCents, locale)}</span>
                        </div>
                        <span className="badge mf-badge-paid">Bundle</span>
                      </div>
                      <div className="d-flex gap-2">
                        {isPackOwned ? (
                          <Link href={`/${locale}/library`} className="btn btn-success btn-sm flex-grow-1">
                            <i className="bi bi-check2-circle me-1" aria-hidden="true" />
                            {dict.common.inLibrary}
                          </Link>
                        ) : (
                          <>
                            <button type="button" className="btn mf-btn-accent btn-sm flex-grow-1" onClick={() => handleBuyPack(pack)}>
                              <i className="bi bi-credit-card me-1" aria-hidden="true" />
                              {isEn ? 'Buy Bundle' : 'Paketi Satın Al'}
                            </button>
                            <button
                              type="button"
                              className={`btn btn-sm ${inCart ? 'btn-success' : 'btn-outline-warning'}`}
                              onClick={() => (inCart ? openCart() : addItem(cartItem))}
                              aria-label={isEn ? 'Add bundle to cart' : 'Paketi sepete ekle'}
                            >
                              <i className={`bi ${inCart ? 'bi-cart-check' : 'bi-cart-plus'}`} aria-hidden="true" />
                            </button>
                          </>
                        )}
                      </div>
                    </div>
                  </div>
                </article>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
