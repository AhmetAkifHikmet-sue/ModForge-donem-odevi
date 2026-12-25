'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth, useCart, useCheckout } from '@/components/providers/AppProviders';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { CompatibilityCheckResponse, CompatibilityIssueDto } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { formatCartModlistTxt, triggerTextFileDownload } from '@/lib/playerHelpers';

interface DisplayWarning {
  severity: 'danger' | 'warning' | 'info';
  kind: 'conflict' | 'dependency' | 'version';
  issue: CompatibilityIssueDto;
}

interface CartDrawerProps {
  locale: Locale;
}

export function CartDrawer({ locale }: CartDrawerProps) {
  const { user, showToast } = useAppAuth();
  const { items, isOpen, closeCart, removeItem, clearCart, subtotalCents } = useCart();
  const { openCheckout } = useCheckout();

  const [compatWarnings, setCompatWarnings] = useState<DisplayWarning[]>([]);
  const [isCheckingCompat, setIsCheckingCompat] = useState(false);
  const [compatError, setCompatError] = useState<string | null>(null);
  const [isCompatible, setIsCompatible] = useState<boolean>(true);

  const modIdsKey = items
    .filter((item) => item.kind === 'mod' && Boolean(item.modId))
    .map((item) => item.modId as string)
    .sort()
    .join(',');

  const checkCompatibility = useCallback(
    async (signal?: AbortSignal) => {
      const modIds = modIdsKey ? modIdsKey.split(',') : [];
      if (modIds.length === 0) {
        setCompatWarnings([]);
        setIsCompatible(true);
        setCompatError(null);
        return;
      }

      setIsCheckingCompat(true);
      setCompatError(null);
      try {
        const res = await apiFetch<CompatibilityCheckResponse>(API_ROUTES.checkout.checkCompatibility, {
          method: 'POST',
          locale,
          skipAuth: !user,
          signal,
          body: JSON.stringify({ modIds }),
        });

        const merged: DisplayWarning[] = [
          ...(res.conflicts ?? []).map((issue) => ({ severity: 'danger' as const, kind: 'conflict' as const, issue })),
          ...(res.missingDependencies ?? []).map((issue) => ({ severity: 'warning' as const, kind: 'dependency' as const, issue })),
          ...(res.versionMismatches ?? []).map((issue) => ({ severity: 'info' as const, kind: 'version' as const, issue })),
        ];
        setCompatWarnings(merged);
        setIsCompatible(res.isCompatible);
      } catch (err) {
        if (err instanceof Error && err.name === 'AbortError') return;
        setCompatError(
          err instanceof Error
            ? err.message
            : locale === 'en'
              ? 'Compatibility check could not be completed.'
              : 'Uyumluluk kontrolü tamamlanamadı.'
        );
      } finally {
        setIsCheckingCompat(false);
      }
    },
    [locale, modIdsKey, user]
  );

  useEffect(() => {
    if (!isOpen) return;
    const controller = new AbortController();
    void checkCompatibility(controller.signal);
    return () => controller.abort();
  }, [isOpen, checkCompatibility]);

  useEffect(() => {
    if (!isOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') closeCart();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isOpen, closeCart]);

  if (!isOpen) return null;

  const isEn = locale === 'en';

  const handleCheckoutClick = () => {
    if (items.length === 0) return;
    if (!user) {
      showToast(
        isEn ? 'Please sign in to complete your purchase.' : 'Satın alma işlemini tamamlamak için giriş yapın.',
        'warning'
      );
      return;
    }
    closeCart();
    openCheckout(items, { clearCartOnSuccess: true });
  };

  const handleCopyModlist = async () => {
    try {
      const content = formatCartModlistTxt(items, locale);
      await navigator.clipboard.writeText(content);
      showToast(
        isEn ? 'modlist.txt copied to clipboard.' : 'modlist.txt panoya kopyalandı.',
        'info'
      );
    } catch {
      showToast(
        isEn ? 'Could not copy modlist.' : 'Liste panoya kopyalanamadı.',
        'warning'
      );
    }
  };

  const handleDownloadModlist = () => {
    const content = formatCartModlistTxt(items, locale);
    triggerTextFileDownload('modlist.txt', content);
    showToast(
      isEn ? 'modlist.txt downloaded.' : 'modlist.txt indirildi.',
      'success'
    );
  };

  return (
    <>
      <div className="mf-overlay-backdrop" onClick={closeCart} aria-hidden="true" />
      <aside
        className="mf-cart-drawer d-flex flex-column"
        role="dialog"
        aria-modal="true"
        aria-label={isEn ? 'Shopping Cart' : 'Alışveriş Sepeti'}
      >
        <div className="d-flex justify-content-between align-items-center p-3 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
          <h2 className="h5 mb-0 d-flex align-items-center gap-2">
            <i className="bi bi-cart3 text-warning" aria-hidden="true" />
            <span>{isEn ? 'Cart' : 'Sepetim'}</span>
            <span className="badge mf-badge-accent">{items.length}</span>
          </h2>
          <button
            type="button"
            className="btn-close"
            aria-label={isEn ? 'Close cart' : 'Sepeti kapat'}
            onClick={closeCart}
          />
        </div>

        <div className="flex-grow-1 overflow-y-auto p-3 d-flex flex-column gap-3">
          {items.length === 0 ? (
            <div className="text-center py-5">
              <i className="bi bi-cart-x fs-1 mf-muted d-block mb-2" aria-hidden="true" />
              <p className="fw-semibold mb-1">{isEn ? 'Your cart is empty' : 'Sepetiniz boş'}</p>
              <p className="small mf-muted mb-3">
                {isEn ? 'Add paid mods or discounted ModPacks to check compatibility and checkout.' : 'Uyumluluk kontrolü ve hızlı ödeme için mod veya ModPaketi ekleyin.'}
              </p>
              <Link href={`/${locale}/search?isPaid=true`} className="btn mf-btn-accent btn-sm" onClick={closeCart}>
                {isEn ? 'Browse Paid Mods' : 'Ücretli Modları Keşfet'}
              </Link>
            </div>
          ) : (
            <>
              <div className="d-flex flex-column gap-2">
                {items.map((item) => (
                  <div key={item.id} className="mf-elevated p-2 d-flex align-items-center gap-2">
                    {item.thumbnailUrl ? (
                      <img
                        src={item.thumbnailUrl}
                        alt={item.title}
                        className="rounded object-fit-cover flex-shrink-0"
                        style={{ width: 56, height: 42 }}
                      />
                    ) : (
                      <div
                        className="rounded d-flex align-items-center justify-content-center flex-shrink-0"
                        style={{ width: 56, height: 42, backgroundColor: 'var(--mf-bg-canvas)' }}
                      >
                        <i
                          className={`bi ${
                            item.kind === 'modpack'
                              ? 'bi-boxes'
                              : item.kind === 'plan'
                                ? 'bi-gem text-warning'
                                : 'bi-box'
                          } mf-muted`}
                          aria-hidden="true"
                        />
                      </div>
                    )}
                    <div className="flex-grow-1 min-w-0">
                      <div className="fw-semibold small text-truncate">{item.title}</div>
                      <div className="d-flex align-items-center gap-2 small">
                        <span className="badge text-bg-secondary" style={{ fontSize: '0.68rem' }}>
                          {item.kind === 'modpack' ? 'ModPack' : item.kind === 'plan' ? 'Premium' : 'Mod'}
                        </span>
                        <span className="text-warning fw-semibold">{formatPrice(item.priceCents, locale)}</span>
                      </div>
                    </div>
                    <button
                      type="button"
                      className="btn btn-outline-danger btn-sm"
                      aria-label={`${item.title} ${isEn ? 'remove' : 'kaldır'}`}
                      onClick={() => removeItem(item.id)}
                    >
                      <i className="bi bi-trash3" aria-hidden="true" />
                    </button>
                  </div>
                ))}
              </div>

              {modIdsKey && (
                <section className="mf-elevated p-3 d-flex flex-column gap-2" aria-label={isEn ? 'Compatibility Check' : 'Uyumluluk Kontrolü'}>
                  <div className="d-flex justify-content-between align-items-center">
                    <h3 className="h6 mb-0 small fw-bold d-flex align-items-center gap-2">
                      <i className="bi bi-shield-check text-info" aria-hidden="true" />
                      {isEn ? 'Compatibility Check' : 'Uyumluluk Kontrolü'}
                    </h3>
                    <button
                      type="button"
                      className="btn btn-link btn-sm p-0 text-decoration-none"
                      disabled={isCheckingCompat}
                      onClick={() => void checkCompatibility()}
                    >
                      {isEn ? 'Re-check' : 'Yenile'}
                    </button>
                  </div>

                  {isCheckingCompat ? (
                    <div className="small mf-muted d-flex align-items-center gap-2">
                      <span className="spinner-border spinner-border-sm" aria-hidden="true" />
                      <span>{isEn ? 'Checking conflicts & dependencies...' : 'Çakışma ve bağımlılıklar kontrol ediliyor...'}</span>
                    </div>
                  ) : compatError ? (
                    <div className="alert alert-warning py-2 px-2 small mb-0 d-flex justify-content-between align-items-center gap-2">
                      <span>{compatError}</span>
                      <button type="button" className="btn btn-outline-dark btn-sm py-0" onClick={() => void checkCompatibility()}>
                        {isEn ? 'Retry' : 'Dene'}
                      </button>
                    </div>
                  ) : compatWarnings.length === 0 && isCompatible ? (
                    <div className="small text-success d-flex align-items-center gap-1">
                      <i className="bi bi-check-circle-fill" aria-hidden="true" />
                      <span>{isEn ? 'No known conflicts or missing dependencies.' : 'Bilinen çakışma veya eksik bağımlılık bulunmadı.'}</span>
                    </div>
                  ) : (
                    <div className="d-flex flex-column gap-2">
                      {compatWarnings.map((warning, idx) => {
                        const cls =
                          warning.severity === 'danger'
                            ? 'alert-danger'
                            : warning.severity === 'info'
                              ? 'alert-info'
                              : 'alert-warning';
                        const icon =
                          warning.kind === 'conflict'
                            ? 'bi-exclamation-octagon-fill'
                            : warning.kind === 'version'
                              ? 'bi-info-circle-fill'
                              : 'bi-exclamation-triangle-fill';
                        return (
                          <div key={`${warning.issue.issueType}-${warning.issue.modId}-${idx}`} className={`alert ${cls} py-2 px-2 small mb-0 d-flex gap-2`}>
                            <i className={`bi ${icon} flex-shrink-0`} aria-hidden="true" />
                            <span>{warning.issue.message}</span>
                          </div>
                        );
                      })}
                    </div>
                  )}
                </section>
              )}
            </>
          )}
        </div>

        {items.length > 0 && (
          <div className="p-3 border-top d-flex flex-column gap-2" style={{ borderColor: 'var(--mf-border)' }}>
            <div className="d-flex justify-content-between align-items-center">
              <span className="mf-muted small">{isEn ? 'Subtotal' : 'Ara Toplam'}</span>
              <span className="fs-5 fw-bold text-warning">{formatPrice(subtotalCents, locale)}</span>
            </div>
            <button type="button" className="btn mf-btn-accent w-100" onClick={handleCheckoutClick}>
              <i className="bi bi-credit-card me-2" aria-hidden="true" />
              {isEn ? 'Proceed to Checkout' : 'Ödemeye Geç'}
            </button>
            <div className="d-flex gap-2">
              <button
                type="button"
                className="btn btn-outline-secondary btn-sm flex-grow-1"
                onClick={handleDownloadModlist}
              >
                <i className="bi bi-file-text me-1" aria-hidden="true" />
                modlist.txt
              </button>
              <button
                type="button"
                className="btn btn-outline-secondary btn-sm"
                onClick={() => void handleCopyModlist()}
                aria-label={isEn ? 'Copy modlist.txt' : 'modlist.txt kopyala'}
              >
                <i className="bi bi-clipboard me-1" aria-hidden="true" />
                {isEn ? 'Copy' : 'Kopyala'}
              </button>
            </div>
            <div className="d-flex justify-content-between align-items-center">
              <button type="button" className="btn btn-link btn-sm text-danger p-0 text-decoration-none" onClick={clearCart}>
                {isEn ? 'Clear cart' : 'Sepeti temizle'}
              </button>
              <span className="small mf-muted">
                {isEn ? 'Promo codes accepted at checkout' : 'Kupon kodu ödemede girilebilir'}
              </span>
            </div>
          </div>
        )}
      </aside>
    </>
  );
}
