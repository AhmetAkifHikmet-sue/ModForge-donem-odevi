'use client';

import { useParams } from 'next/navigation';
import { useEffect, useState } from 'react';
import { useAppAuth, useCart, useCheckout } from '@/components/providers/AppProviders';
import { ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { CartItem, QuotaPolicy, SubscriptionPlan, WalletSummary } from '@/lib/api/contracts';
import { getDictionary } from '@/lib/i18n/dictionaries';

export default function PlansPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const dict = getDictionary(locale);

  const { user, showToast } = useAppAuth();
  const { addItem, hasItem, openCart } = useCart();
  const { openCheckout, lastOrderVersion } = useCheckout();

  const [plans, setPlans] = useState<SubscriptionPlan[]>([]);
  const [quota, setQuota] = useState<QuotaPolicy | null>(null);
  const [wallet, setWallet] = useState<WalletSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  useEffect(() => {
    const load = async () => {
      try {
        const [p, q] = await Promise.all([
          apiFetch<SubscriptionPlan[]>(API_ROUTES.plans, { skipAuth: true, locale }),
          apiFetch<QuotaPolicy>(API_ROUTES.quotas, { skipAuth: !user, locale }),
        ]);
        setPlans(p);
        setQuota(q);
        if (user) {
          const w = await apiFetch<WalletSummary>(`${API_ROUTES.donations}/wallet`, { locale });
          setWallet(w);
        } else {
          setWallet(null);
        }
      } catch (err) {
        setError(err instanceof Error ? err.message : isEn ? 'Could not load plans.' : 'Planlar alınamadı.');
      } finally {
        setIsLoading(false);
      }
    };
    void load();
  }, [user, locale, isEn, lastOrderVersion]);

  if (isLoading) return <LoadingSkeleton rows={2} />;
  if (error) return <ErrorAlert title={dict.common.errorTitle} message={error} />;

  const buildPlanCartItem = (plan: SubscriptionPlan): CartItem => ({
    id: `plan-${plan.id}`,
    kind: 'plan',
    planId: plan.id,
    title: isEn ? `${plan.nameEn} (1 Month)` : `${plan.nameTr} (1 Ay)`,
    priceCents: plan.monthlyPriceCents,
    authorName: 'ModForge',
  });

  const handleBuyPlanNow = (plan: SubscriptionPlan) => {
    if (!user) {
      showToast(
        isEn ? 'Please sign in to purchase a Premium plan.' : 'Premium plan satın almak için giriş yapmalısınız.',
        'warning'
      );
      return;
    }
    openCheckout([buildPlanCartItem(plan)], { clearCartOnSuccess: false });
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div>
        <h1 className="h3 mb-1">
          {isEn ? 'Plans, Download Quotas & Donation Points' : 'Planlar, İndirme Kotaları & Bağış Puanları'}
        </h1>
        <p className="mf-muted mb-0">
          {isEn
            ? 'Free tier is always available; Premium unlocks high-speed servers, concurrent downloads, and bulk collections.'
            : 'Ücretsiz kullanım her zaman açıktır; Premium yüksek hız, eşzamanlı indirme ve toplu koleksiyon hakkı sunar.'}
        </p>
      </div>

      {quota && (
        <div className="mf-elevated p-3 d-flex flex-wrap gap-3 gap-md-4 small">
          <span>
            {isEn ? 'Active Plan:' : 'Aktif Plan:'}{' '}
            <strong className="text-uppercase text-warning">{quota.planCode}</strong>
          </span>
          <span>
            {isEn ? 'Speed Limit:' : 'Hız Limiti:'}{' '}
            <strong>{Math.round(quota.maxSpeedKbps / 1024)} MB/sn</strong>
          </span>
          <span>
            {isEn ? 'Concurrent Downloads:' : 'Eşzamanlı İndirme:'}{' '}
            <strong>{quota.maxConcurrentDownloads}</strong>
          </span>
          <span>
            {isEn ? 'Bulk Collections:' : 'Toplu Koleksiyon:'}{' '}
            <strong>{quota.canBulkDownloadCollections ? (isEn ? 'Yes' : 'Evet') : isEn ? 'No' : 'Hayır'}</strong>
          </span>
        </div>
      )}

      <div className="row g-3">
        {plans.map((plan) => {
          const isPaidPlan = plan.monthlyPriceCents > 0;
          const isActivePlan = quota?.planCode.toLowerCase() === plan.code.toLowerCase();
          const cartItem = buildPlanCartItem(plan);
          const inCart = hasItem(cartItem.id);

          return (
            <div key={plan.id} className="col-12 col-md-6">
              <article className={`mf-surface p-3 p-md-4 h-100 d-flex flex-column justify-content-between gap-3 ${plan.code === 'premium' ? 'border-warning' : ''}`}>
                <div className="d-flex flex-column gap-3">
                  <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                    <div className="d-flex align-items-center gap-2">
                      <h2 className="h4 mb-0">{isEn ? plan.nameEn : plan.nameTr}</h2>
                      {isActivePlan && (
                        <span className="badge mf-badge-clean">
                          {isEn ? 'Active' : 'Aktif'}
                        </span>
                      )}
                    </div>
                    <span className="h5 mb-0 text-warning">
                      {plan.monthlyPriceCents === 0
                        ? dict.common.free
                        : `${formatPrice(plan.monthlyPriceCents, locale)}${isEn ? '/mo' : '/ay'}`}
                    </span>
                  </div>
                  <ul className="list-unstyled d-flex flex-column gap-2 small mb-0">
                    <li>
                      <i className="bi bi-check2 text-success me-2" aria-hidden="true" />
                      {isEn ? 'Max speed:' : 'Maks. hız:'} {Math.round(plan.maxSpeedKbps / 1024)} MB/sn
                    </li>
                    <li>
                      <i className="bi bi-check2 text-success me-2" aria-hidden="true" />
                      {isEn ? 'Concurrent downloads:' : 'Eşzamanlı indirme:'} {plan.maxConcurrentDownloads}
                    </li>
                    <li>
                      <i className="bi bi-check2 text-success me-2" aria-hidden="true" />
                      {isEn ? 'Bulk collection download:' : 'Koleksiyon toplu indirme:'}{' '}
                      {plan.canBulkDownloadCollections ? (isEn ? 'Enabled' : 'Açık') : isEn ? 'Disabled' : 'Kapalı'}
                    </li>
                    <li>
                      <i className="bi bi-check2 text-success me-2" aria-hidden="true" />
                      {isEn ? 'Ad-free experience:' : 'Reklamsız deneyim:'}{' '}
                      {plan.isAdFree ? (isEn ? 'Yes' : 'Evet') : isEn ? 'No' : 'Hayır'}
                    </li>
                  </ul>
                </div>

                {isPaidPlan && (
                  <div className="d-flex flex-wrap gap-2 pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
                    <button
                      type="button"
                      className={`btn btn-sm flex-grow-1 ${inCart ? 'btn-success' : 'btn-outline-warning'}`}
                      onClick={() => (inCart ? openCart() : addItem(cartItem))}
                    >
                      <i className={`bi ${inCart ? 'bi-cart-check' : 'bi-cart-plus'} me-1`} aria-hidden="true" />
                      {inCart ? dict.common.inCart : dict.common.addToCart}
                    </button>
                    <button
                      type="button"
                      className="btn btn-sm mf-btn-accent flex-grow-1"
                      onClick={() => handleBuyPlanNow(plan)}
                    >
                      <i className="bi bi-credit-card me-1" aria-hidden="true" />
                      {isActivePlan
                        ? isEn
                          ? 'Extend 1 Month'
                          : '1 Ay Uzat'
                        : dict.common.buyNow}
                    </button>
                  </div>
                )}
              </article>
            </div>
          );
        })}
      </div>

      {wallet && (
        <section className="mf-surface p-3 p-md-4">
          <h2 className="h5 mb-2">
            {isEn ? 'My Donation Points Wallet' : 'Bağış Puanı Cüzdanım (Donation Points)'}
          </h2>
          <div className="h3 text-warning mb-3">{wallet.balancePoints} DP</div>
          {wallet.recentEntries.length === 0 ? (
            <p className="small mf-muted mb-0">
              {isEn ? 'No point transactions yet.' : 'Henüz puan hareketiniz yok.'}
            </p>
          ) : (
            <div className="d-flex flex-column gap-2">
              {wallet.recentEntries.map((entry) => (
                <div key={entry.id} className="mf-elevated p-2 d-flex justify-content-between gap-2 small">
                  <span>{entry.reason}</span>
                  <strong className={`flex-shrink-0 ${entry.deltaPoints >= 0 ? 'text-success' : 'text-danger'}`}>
                    {entry.deltaPoints >= 0 ? `+${entry.deltaPoints}` : entry.deltaPoints} DP
                  </strong>
                </div>
              ))}
            </div>
          )}
        </section>
      )}
    </div>
  );
}
