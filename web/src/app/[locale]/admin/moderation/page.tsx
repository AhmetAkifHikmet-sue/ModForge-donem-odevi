'use client';

import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { AdminGamesTab, AdminModsTab, AdminUsersTab } from '@/components/admin/AdminCatalogTabs';
import { ActivityAuditViewer } from '@/components/admin/AdminActivityAuditTab';
import { AdminOrdersTab, AdminPayoutsTab, AdminPromosTab } from '@/components/admin/AdminMonetizationTabs';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type {
  AdminGameDto,
  AdminModDto,
  AdminPromoDto,
  AdminUserDto,
  DmcaClaim,
  ModerationReport,
  OrderDto,
  PagedResponse,
  PayoutRequestDto,
} from '@/lib/api/contracts';

type AdminTab =
  | 'orders'
  | 'payouts'
  | 'promos'
  | 'games'
  | 'mods'
  | 'users'
  | 'reports'
  | 'audit';

function extractArray<T>(input: T[] | PagedResponse<T> | null | undefined): T[] {
  if (!input) return [];
  if (Array.isArray(input)) return input;
  if (Array.isArray(input.items)) return input.items;
  return [];
}

export default function ModerationDashboardPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();

  const [activeTab, setActiveTab] = useState<AdminTab>('orders');
  const [orders, setOrders] = useState<OrderDto[]>([]);
  const [payouts, setPayouts] = useState<PayoutRequestDto[]>([]);
  const [promos, setPromos] = useState<AdminPromoDto[]>([]);
  const [games, setGames] = useState<AdminGameDto[]>([]);
  const [mods, setMods] = useState<AdminModDto[]>([]);
  const [users, setUsers] = useState<AdminUserDto[]>([]);
  const [reports, setReports] = useState<ModerationReport[]>([]);
  const [dmca, setDmca] = useState<DmcaClaim[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const isAuthorized = user?.roles.some((r) => r === 'Moderator' || r === 'Admin') ?? false;

  const loadAll = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const results = await Promise.allSettled([
        apiFetch<OrderDto[] | PagedResponse<OrderDto>>(API_ROUTES.admin.orders, { locale }),
        apiFetch<PayoutRequestDto[] | PagedResponse<PayoutRequestDto>>(API_ROUTES.admin.payouts, { locale }),
        apiFetch<AdminPromoDto[] | PagedResponse<AdminPromoDto>>(API_ROUTES.admin.promos, { locale }),
        apiFetch<AdminGameDto[] | PagedResponse<AdminGameDto>>(API_ROUTES.admin.games, { locale }),
        apiFetch<AdminModDto[] | PagedResponse<AdminModDto>>(API_ROUTES.admin.mods, { locale }),
        apiFetch<AdminUserDto[] | PagedResponse<AdminUserDto>>(API_ROUTES.admin.users, { locale }),
        apiFetch<PagedResponse<ModerationReport>>(`${API_ROUTES.moderation}/reports`, { locale }),
        apiFetch<DmcaClaim[]>(`${API_ROUTES.moderation}/dmca`, { locale }),
      ]);

      if (results[0].status === 'fulfilled') setOrders(extractArray(results[0].value));
      if (results[1].status === 'fulfilled') setPayouts(extractArray(results[1].value));
      if (results[2].status === 'fulfilled') setPromos(extractArray(results[2].value));
      if (results[3].status === 'fulfilled') setGames(extractArray(results[3].value));
      if (results[4].status === 'fulfilled') setMods(extractArray(results[4].value));
      if (results[5].status === 'fulfilled') setUsers(extractArray(results[5].value));
      if (results[6].status === 'fulfilled') setReports(extractArray(results[6].value));
      if (results[7].status === 'fulfilled') setDmca(extractArray(results[7].value));

      const allFailed = results.every((r) => r.status === 'rejected');
      if (allFailed) {
        const firstErr = results[0].status === 'rejected' ? results[0].reason : null;
        setError(firstErr instanceof Error ? firstErr.message : isEn ? 'Could not load admin data.' : 'Yönetim verileri alınamadı.');
      }
    } finally {
      setIsLoading(false);
    }
  }, [isEn, locale]);

  useEffect(() => {
    if (isAuthorized) {
      void loadAll();
    } else {
      setIsLoading(false);
    }
  }, [isAuthorized, loadAll]);

  if (!isAuthorized) {
    return (
      <EmptyState
        title={isEn ? 'Restricted Access' : 'Yetkisiz Erişim'}
        hint={
          isEn
            ? 'This dashboard is restricted to Admin and Moderator roles. Sign in via the Admin Portal.'
            : 'Bu panel yalnızca Moderatör ve Admin rolleri içindir. Admin Giriş Portalından giriş yapın.'
        }
        icon="bi-shield-lock"
      />
    );
  }

  const resolveReport = async (id: string, quarantine: boolean) => {
    try {
      await apiFetch(`${API_ROUTES.moderation}/reports/${id}/resolve`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          status: 3,
          resolutionNote: quarantine ? 'Mod karantinaya alındı.' : 'İncelendi ve kapatıldı.',
          quarantineTargetMod: quarantine,
        }),
      });
      await loadAll();
      showToast(isEn ? 'Report resolved.' : 'Rapor sonuçlandırıldı.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Resolve failed.' : 'İşlem başarısız.', 'danger');
    }
  };

  const tabs: { key: AdminTab; label: string; icon: string }[] = [
    { key: 'orders', label: isEn ? 'Orders & Refunds' : 'Siparişler & İade', icon: 'bi-receipt' },
    { key: 'payouts', label: isEn ? 'Payouts' : 'Ödeme Çekimleri', icon: 'bi-bank' },
    { key: 'promos', label: isEn ? 'Promos' : 'Kuponlar', icon: 'bi-ticket-perforated' },
    { key: 'games', label: isEn ? 'Games' : 'Oyunlar', icon: 'bi-controller' },
    { key: 'mods', label: isEn ? 'Mods' : 'Modlar', icon: 'bi-boxes' },
    { key: 'users', label: isEn ? 'Users' : 'Kullanıcılar', icon: 'bi-people' },
    { key: 'reports', label: isEn ? 'Reports & DMCA' : 'Şikâyetler & DMCA', icon: 'bi-flag' },
    { key: 'audit', label: isEn ? 'Audit Logs' : 'Audit Loglar', icon: 'bi-journal-text' },
  ];

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-0">{isEn ? 'Admin Control Center' : 'Yönetim & Moderasyon Paneli'}</h1>
          <p className="small mf-muted mb-0">
            {isEn ? 'Orders, atomic refunds, payouts, promos, catalog CRUD, reports & audit trail.' : 'Siparişler, atomik iadeler, ödemeler, kuponlar, CRUD yönetimi, şikâyetler ve audit loglar.'}
          </p>
        </div>
        <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => void loadAll()}>
          <i className="bi bi-arrow-clockwise me-1" aria-hidden="true" />
          {isEn ? 'Refresh All' : 'Tümünü Yenile'}
        </button>
      </div>

      <section className="row g-3" aria-label="KPI Summary">
        <div className="col-6 col-lg-3">
          <div className="mf-kpi-card p-3">
            <div className="small mf-muted">{isEn ? 'Orders' : 'Siparişler'}</div>
            <div className="fs-3 fw-bold text-warning">{orders.length}</div>
          </div>
        </div>
        <div className="col-6 col-lg-3">
          <div className="mf-kpi-card p-3">
            <div className="small mf-muted">{isEn ? 'Mods' : 'Modlar'}</div>
            <div className="fs-3 fw-bold text-info">{mods.length}</div>
          </div>
        </div>
        <div className="col-6 col-lg-3">
          <div className="mf-kpi-card p-3">
            <div className="small mf-muted">{isEn ? 'Users' : 'Kullanıcılar'}</div>
            <div className="fs-3 fw-bold text-success">{users.length}</div>
          </div>
        </div>
        <div className="col-6 col-lg-3">
          <div className="mf-kpi-card p-3">
            <div className="small mf-muted">{isEn ? 'Reports' : 'Şikâyetler'}</div>
            <div className="fs-3 fw-bold text-danger">{reports.length}</div>
          </div>
        </div>
      </section>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadAll()} />}

      <ul className="nav nav-pills flex-wrap gap-1" role="tablist">
        {tabs.map((tab) => (
          <li key={tab.key} className="nav-item">
            <button
              type="button"
              role="tab"
              aria-selected={activeTab === tab.key}
              className={`btn btn-sm ${activeTab === tab.key ? 'mf-btn-accent' : 'btn-outline-secondary'}`}
              onClick={() => setActiveTab(tab.key)}
            >
              <i className={`bi ${tab.icon} me-1`} aria-hidden="true" />
              {tab.label}
            </button>
          </li>
        ))}
      </ul>

      {isLoading ? (
        <LoadingSkeleton rows={5} variant="list" />
      ) : (
        <>
          {activeTab === 'orders' && <AdminOrdersTab orders={orders} locale={locale} onRefresh={loadAll} />}
          {activeTab === 'payouts' && <AdminPayoutsTab payouts={payouts} locale={locale} onRefresh={loadAll} />}
          {activeTab === 'promos' && <AdminPromosTab promos={promos} locale={locale} onRefresh={loadAll} />}
          {activeTab === 'games' && <AdminGamesTab games={games} locale={locale} onRefresh={loadAll} />}
          {activeTab === 'mods' && <AdminModsTab mods={mods} locale={locale} onRefresh={loadAll} />}
          {activeTab === 'users' && <AdminUsersTab users={users} locale={locale} onRefresh={loadAll} />}

          {activeTab === 'reports' && (
            <div className="row g-4">
              <div className="col-12 col-lg-7">
                <div className="mf-surface p-4">
                  <h2 className="h5 mb-3">{isEn ? `Report Queue (${reports.length})` : `Şikâyet Kuyruğu (${reports.length})`}</h2>
                  {reports.length === 0 ? (
                    <p className="small mf-muted mb-0">{isEn ? 'No open reports.' : 'Açık şikâyet bulunmuyor.'}</p>
                  ) : (
                    <div className="d-flex flex-column gap-2">
                      {reports.map((r) => (
                        <div key={r.id} className="mf-elevated p-3 d-flex flex-wrap justify-content-between align-items-center gap-2">
                          <div>
                            <strong>{r.reason}</strong>
                            <div className="small mf-muted">{isEn ? 'Target:' : 'Hedef:'} {r.targetId}</div>
                          </div>
                          <div className="d-flex gap-2">
                            <button type="button" className="btn btn-outline-success btn-sm" onClick={() => void resolveReport(r.id, false)}>
                              {isEn ? 'Resolve' : 'Çöz'}
                            </button>
                            <button type="button" className="btn btn-outline-danger btn-sm" onClick={() => void resolveReport(r.id, true)}>
                              {isEn ? 'Quarantine' : 'Karantinaya Al'}
                            </button>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              </div>
              <div className="col-12 col-lg-5">
                <div className="mf-surface p-4">
                  <h2 className="h5 mb-3">DMCA / {isEn ? 'Copyright Claims' : 'Telif Talepleri'} ({dmca.length})</h2>
                  {dmca.length === 0 ? (
                    <p className="small mf-muted mb-0">{isEn ? 'No pending DMCA claims.' : 'Bekleyen DMCA talebi yok.'}</p>
                  ) : (
                    <div className="d-flex flex-column gap-2">
                      {dmca.map((c) => (
                        <div key={c.id} className="mf-elevated p-3 small">
                          <strong>{c.claimantName}</strong>
                          <div className="mf-muted">{c.description}</div>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              </div>
            </div>
          )}

          {activeTab === 'audit' && <ActivityAuditViewer locale={locale} mode="admin" />}
        </>
      )}
    </div>
  );
}
