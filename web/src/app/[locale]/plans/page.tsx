'use client';

import { useParams } from 'next/navigation';
import { useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { QuotaPolicy, SubscriptionPlan, WalletSummary } from '@/lib/api/contracts';

export default function PlansPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const { user } = useAppAuth();
  const [plans, setPlans] = useState<SubscriptionPlan[]>([]);
  const [quota, setQuota] = useState<QuotaPolicy | null>(null);
  const [wallet, setWallet] = useState<WalletSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  useEffect(() => {
    const load = async () => {
      try {
        const [p, q] = await Promise.all([
          apiFetch<SubscriptionPlan[]>(API_ROUTES.plans, { skipAuth: true }),
          apiFetch<QuotaPolicy>(API_ROUTES.quotas),
        ]);
        setPlans(p);
        setQuota(q);
        if (user) {
          const w = await apiFetch<WalletSummary>(`${API_ROUTES.donations}/wallet`);
          setWallet(w);
        }
      } catch (err) {
        setError(err instanceof Error ? err.message : 'Planlar alınamadı.');
      } finally {
        setIsLoading(false);
      }
    };
    void load();
  }, [user]);

  if (isLoading) return <LoadingSkeleton rows={2} />;
  if (error) return <ErrorAlert title="Hata" message={error} />;

  return (
    <div className="d-flex flex-column gap-4">
      <div>
        <h1 className="h3 mb-1">Planlar, İndirme Kotaları &amp; Bağış Puanları</h1>
        <p className="mf-muted mb-0">Ücretsiz kullanım her zaman açıktır; Premium hız, eşzamanlı indirme ve toplu koleksiyon hakkı sunar.</p>
      </div>

      {quota && (
        <div className="mf-elevated p-3 d-flex flex-wrap gap-4 small">
          <span>Aktif Plan: <strong className="text-uppercase text-warning">{quota.planCode}</strong></span>
          <span>Hız Limiti: <strong>{Math.round(quota.maxSpeedKbps / 1024)} MB/sn</strong></span>
          <span>Eşzamanlı İndirme: <strong>{quota.maxConcurrentDownloads}</strong></span>
          <span>Toplu Koleksiyon: <strong>{quota.canBulkDownloadCollections ? 'Evet' : 'Hayır'}</strong></span>
        </div>
      )}

      <div className="row g-3">
        {plans.map((plan) => (
          <div key={plan.id} className="col-12 col-md-6">
            <article className={`mf-surface p-4 h-100 d-flex flex-column gap-3 ${plan.code === 'premium' ? 'border-warning' : ''}`}>
              <div className="d-flex justify-content-between align-items-center">
                <h2 className="h4 mb-0">{locale === 'en' ? plan.nameEn : plan.nameTr}</h2>
                <span className="h5 mb-0 text-warning">
                  {plan.monthlyPriceCents === 0 ? 'Ücretsiz' : `$${(plan.monthlyPriceCents / 100).toFixed(2)}/ay`}
                </span>
              </div>
              <ul className="list-unstyled d-flex flex-column gap-2 small mb-0">
                <li><i className="bi bi-check2 text-success me-2" aria-hidden="true" />Maks. hız: {Math.round(plan.maxSpeedKbps / 1024)} MB/sn</li>
                <li><i className="bi bi-check2 text-success me-2" aria-hidden="true" />Eşzamanlı indirme: {plan.maxConcurrentDownloads}</li>
                <li><i className="bi bi-check2 text-success me-2" aria-hidden="true" />Koleksiyon toplu indirme: {plan.canBulkDownloadCollections ? 'Açık' : 'Kapalı'}</li>
                <li><i className="bi bi-check2 text-success me-2" aria-hidden="true" />Reklamsız deneyim: {plan.isAdFree ? 'Evet' : 'Hayır'}</li>
              </ul>
            </article>
          </div>
        ))}
      </div>

      {wallet && (
        <section className="mf-surface p-4">
          <h2 className="h5 mb-2">Bağış Puanı Cüzdanım (Donation Points)</h2>
          <div className="h3 text-warning mb-3">{wallet.balancePoints} DP</div>
          {wallet.recentEntries.length === 0 ? (
            <p className="small mf-muted mb-0">Henüz puan hareketiniz yok.</p>
          ) : (
            <div className="d-flex flex-column gap-2">
              {wallet.recentEntries.map((entry) => (
                <div key={entry.id} className="mf-elevated p-2 d-flex justify-content-between small">
                  <span>{entry.reason}</span>
                  <strong className={entry.deltaPoints >= 0 ? 'text-success' : 'text-danger'}>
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
