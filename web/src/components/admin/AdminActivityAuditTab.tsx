'use client';

import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatPrice, getStoredAccessToken } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES } from '@/lib/api/constants';
import type {
  ActivityAuditCategory,
  ActivityAuditLogDto,
  ActivityAuditSummaryDto,
  PagedResponse,
} from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface ActivityAuditViewerProps {
  locale: Locale;
  mode: 'admin' | 'user';
}

function getCategoryMeta(category: ActivityAuditCategory, isEn: boolean): { label: string; badge: string; icon: string } {
  switch (category) {
    case 1:
      return { label: isEn ? 'Session / Auth' : 'Oturum', badge: 'text-bg-info', icon: 'bi-box-arrow-in-right' };
    case 2:
      return { label: isEn ? 'Purchase' : 'Alım / Ödeme', badge: 'text-bg-warning', icon: 'bi-bag-check' };
    case 3:
      return { label: isEn ? 'Change' : 'Değişiklik', badge: 'text-bg-primary', icon: 'bi-pencil-square' };
    case 4:
      return { label: isEn ? 'Download' : 'İndirme', badge: 'text-bg-success', icon: 'bi-cloud-download' };
    case 5:
      return { label: isEn ? 'Moderation' : 'Moderasyon', badge: 'text-bg-danger', icon: 'bi-shield-exclamation' };
    default:
      return { label: String(category), badge: 'text-bg-secondary', icon: 'bi-activity' };
  }
}

export function ActivityAuditViewer({ locale, mode }: ActivityAuditViewerProps) {
  const isEn = locale === 'en';
  const { showToast } = useAppAuth();

  const [category, setCategory] = useState<ActivityAuditCategory | ''>('');
  const [search, setSearch] = useState('');
  const [submittedSearch, setSubmittedSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<'' | 'true' | 'false'>('');
  const [page, setPage] = useState(1);
  const [logs, setLogs] = useState<ActivityAuditLogDto[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(1);
  const [summary, setSummary] = useState<ActivityAuditSummaryDto | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [isExporting, setIsExporting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const pageSize = 20;

  const loadData = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const qs = new URLSearchParams();
      qs.set('page', String(page));
      qs.set('pageSize', String(pageSize));
      if (category !== '') qs.set('category', String(category));
      if (submittedSearch.trim()) qs.set('q', submittedSearch.trim());
      if (mode === 'admin' && statusFilter !== '') qs.set('isSuccess', statusFilter);

      const endpoint = mode === 'admin' ? API_ROUTES.audit.logs : API_ROUTES.audit.myActivity;
      const requests: [Promise<PagedResponse<ActivityAuditLogDto>>, Promise<ActivityAuditSummaryDto> | null] = [
        apiFetch<PagedResponse<ActivityAuditLogDto>>(`${endpoint}?${qs.toString()}`, { locale }),
        mode === 'admin' ? apiFetch<ActivityAuditSummaryDto>(API_ROUTES.audit.summary, { locale }) : null,
      ];

      const pageRes = await requests[0];
      setLogs(Array.isArray(pageRes?.items) ? pageRes.items : []);
      setTotalCount(pageRes?.totalCount ?? 0);
      setTotalPages(Math.max(1, pageRes?.totalPages ?? 1));

      if (requests[1]) {
        const sumRes = await requests[1];
        setSummary(sumRes);
      }
    } catch (err) {
      setError(
        err instanceof Error
          ? err.message
          : isEn
            ? 'Could not load activity audit records.'
            : 'Aktivite ve denetim kayıtları yüklenemedi.'
      );
    } finally {
      setIsLoading(false);
    }
  }, [category, isEn, locale, mode, page, statusFilter, submittedSearch]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const handleExportCsv = async () => {
    if (mode !== 'admin') return;
    setIsExporting(true);
    try {
      const qs = new URLSearchParams();
      if (category !== '') qs.set('category', String(category));
      if (submittedSearch.trim()) qs.set('q', submittedSearch.trim());
      if (statusFilter !== '') qs.set('isSuccess', statusFilter);

      const token = getStoredAccessToken();
      const res = await fetch(`${API_BASE_URL}${API_ROUTES.audit.exportCsv}?${qs.toString()}`, {
        headers: {
          'Accept-Language': locale,
          ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        cache: 'no-store',
      });
      if (!res.ok) {
        throw new Error(isEn ? `Export failed (${res.status})` : `Dışa aktarım başarısız (${res.status})`);
      }
      const blob = await res.blob();
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = 'modforge-audit-logs.csv';
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      showToast(isEn ? 'Audit CSV downloaded.' : 'Denetim CSV dosyası indirildi.', 'success');
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'CSV export failed', 'danger');
    } finally {
      setIsExporting(false);
    }
  };

  const categories: { value: ActivityAuditCategory | ''; label: string }[] = [
    { value: '', label: isEn ? 'All' : 'Tümü' },
    { value: 1, label: isEn ? 'Logins / Auth' : 'Oturumlar' },
    { value: 2, label: isEn ? 'Purchases' : 'Alımlar' },
    { value: 3, label: isEn ? 'Changes' : 'Değişiklikler' },
    { value: 4, label: isEn ? 'Downloads' : 'İndirmeler' },
    { value: 5, label: isEn ? 'Moderation' : 'Moderasyon' },
  ];

  return (
    <div className="d-flex flex-column gap-3">
      {mode === 'admin' && summary && (
        <div className="row g-2">
          <div className="col-6 col-md-3">
            <div className="mf-elevated p-3 h-100">
              <div className="small mf-muted">{isEn ? 'Logins (OK / Fail)' : 'Oturum (Başarılı / Hata)'}</div>
              <div className="fs-5 fw-bold text-info">
                {summary.authSuccessCount} / <span className="text-danger">{summary.authFailedCount}</span>
              </div>
            </div>
          </div>
          <div className="col-6 col-md-3">
            <div className="mf-elevated p-3 h-100">
              <div className="small mf-muted">{isEn ? 'Purchases & Volume' : 'Alımlar & Hacim'}</div>
              <div className="fs-5 fw-bold text-warning">
                {summary.purchaseCount} ({formatPrice(summary.totalPurchaseVolumeCents, locale)})
              </div>
            </div>
          </div>
          <div className="col-6 col-md-3">
            <div className="mf-elevated p-3 h-100">
              <div className="small mf-muted">{isEn ? 'Data Changes' : 'Veri Değişiklikleri'}</div>
              <div className="fs-5 fw-bold text-primary">{summary.changeCount}</div>
            </div>
          </div>
          <div className="col-6 col-md-3">
            <div className="mf-elevated p-3 h-100">
              <div className="small mf-muted">{isEn ? 'Last 24h Events' : 'Son 24 Saat Kayıt'}</div>
              <div className="fs-5 fw-bold text-success">{summary.last24HoursCount}</div>
            </div>
          </div>
        </div>
      )}

      <div className="mf-surface p-3 p-md-4 d-flex flex-column gap-3">
        <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
          <div>
            <h2 className="h5 mb-0">
              <i className="bi bi-database-check me-2 text-warning" aria-hidden="true" />
              {mode === 'admin'
                ? isEn
                  ? `SQLite Activity & Audit Trail (${totalCount})`
                  : `Taşınabilir SQLite Aktivite & Denetim Kayıtları (${totalCount})`
                : isEn
                  ? `My Logins, Purchases & Changes (${totalCount})`
                  : `Oturum, Alım ve Değişiklik Geçmişim (${totalCount})`}
            </h2>
            <p className="small mf-muted mb-0">
              {isEn
                ? 'Tracks who logged in, who purchased/downloaded mods, and every entity change.'
                : 'Kim ne zaman oturum açtı, kim ne alım/indirme yaptı ve hangi değişiklikler uygulandı burada kaydedilir.'}
            </p>
          </div>
          <div className="d-flex gap-2">
            {mode === 'admin' && (
              <button
                type="button"
                className="btn btn-outline-warning btn-sm"
                onClick={() => void handleExportCsv()}
                disabled={isExporting}
              >
                <i className="bi bi-filetype-csv me-1" aria-hidden="true" />
                {isExporting ? (isEn ? 'Exporting...' : 'İndiriliyor...') : 'CSV'}
              </button>
            )}
            <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => void loadData()}>
              <i className="bi bi-arrow-clockwise me-1" aria-hidden="true" />
              {isEn ? 'Refresh' : 'Yenile'}
            </button>
          </div>
        </div>

        <div className="d-flex flex-wrap gap-2 align-items-center justify-content-between">
          <div className="d-flex flex-wrap gap-1" role="group" aria-label={isEn ? 'Category filter' : 'Kategori filtresi'}>
            {categories.map((cat) => (
              <button
                key={String(cat.value || 'all')}
                type="button"
                className={`btn btn-sm ${category === cat.value ? 'mf-btn-accent' : 'btn-outline-secondary'}`}
                onClick={() => {
                  setCategory(cat.value);
                  setPage(1);
                }}
              >
                {cat.label}
              </button>
            ))}
          </div>

          <form
            className="d-flex flex-wrap gap-2"
            onSubmit={(e) => {
              e.preventDefault();
              setSubmittedSearch(search);
              setPage(1);
            }}
          >
            {mode === 'admin' && (
              <select
                className="form-select form-select-sm"
                style={{ width: 'auto' }}
                aria-label={isEn ? 'Outcome filter' : 'Sonuç filtresi'}
                value={statusFilter}
                onChange={(e) => {
                  setStatusFilter(e.target.value as '' | 'true' | 'false');
                  setPage(1);
                }}
              >
                <option value="">{isEn ? 'All outcomes' : 'Tüm sonuçlar'}</option>
                <option value="true">{isEn ? 'Success only' : 'Başarılı'}</option>
                <option value="false">{isEn ? 'Failed / Blocked' : 'Başarısız / Engelli'}</option>
              </select>
            )}
            <input
              type="search"
              className="form-control form-control-sm"
              style={{ minWidth: 200 }}
              placeholder={isEn ? 'Search user, mod, action...' : 'Kullanıcı, mod, işlem ara...'}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <button type="submit" className="btn btn-outline-secondary btn-sm">
              <i className="bi bi-search" aria-hidden="true" />
            </button>
          </form>
        </div>

        {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadData()} />}

        {isLoading ? (
          <LoadingSkeleton rows={5} variant="list" />
        ) : logs.length === 0 ? (
          <EmptyState
            title={isEn ? 'No activity logs found' : 'Kayıtlı aktivite bulunamadı'}
            hint={
              isEn
                ? 'Sign-ins, purchases, downloads, and catalog changes will appear here automatically.'
                : 'Oturum açma, satın alma, indirme ve düzenleme işlemleri otomatik olarak buraya düşer.'
            }
            icon="bi-journal-check"
          />
        ) : (
          <div className="table-responsive">
            <table className="table table-sm align-middle mb-0">
              <thead>
                <tr>
                  <th>{isEn ? 'Time (UTC / Local)' : 'Tarih / Saat'}</th>
                  <th>{isEn ? 'Category' : 'Kategori'}</th>
                  {mode === 'admin' && <th>{isEn ? 'User' : 'Kullanıcı'}</th>}
                  <th>{isEn ? 'Action & Target' : 'İşlem & Hedef'}</th>
                  <th>{isEn ? 'Details' : 'Değişiklik / Alım Detayı'}</th>
                  <th>{isEn ? 'Status / IP' : 'Durum / IP'}</th>
                </tr>
              </thead>
              <tbody>
                {logs.map((row) => {
                  const meta = getCategoryMeta(row.category, isEn);
                  return (
                    <tr key={row.id}>
                      <td className="small mf-muted text-nowrap">
                        {new Date(row.occurredAtUtc).toLocaleString(isEn ? 'en-US' : 'tr-TR')}
                      </td>
                      <td>
                        <span className={`badge ${meta.badge}`}>
                          <i className={`bi ${meta.icon} me-1`} aria-hidden="true" />
                          {meta.label}
                        </span>
                      </td>
                      {mode === 'admin' && (
                        <td className="small">
                          <div className="fw-semibold">{row.actorUserName || 'system'}</div>
                          {row.actorEmail && <div className="mf-muted" style={{ fontSize: '0.75rem' }}>{row.actorEmail}</div>}
                        </td>
                      )}
                      <td className="small">
                        <code>{row.action}</code>
                        {(row.targetTitle || row.targetType) && (
                          <div className="mf-muted" style={{ fontSize: '0.78rem' }}>
                            {row.targetType}: {row.targetTitle || row.targetId.slice(0, 12)}
                          </div>
                        )}
                      </td>
                      <td className="small">
                        <div>{row.summary}</div>
                        {typeof row.amountCents === 'number' && row.currency !== 'PTS' && (
                          <span className="badge text-bg-warning mt-1">
                            {formatPrice(row.amountCents, locale)}
                          </span>
                        )}
                      </td>
                      <td className="small text-nowrap">
                        <span className={`badge ${row.isSuccess ? 'mf-badge-clean' : 'text-bg-danger'} me-1`}>
                          {row.isSuccess ? (isEn ? 'OK' : 'Başarılı') : isEn ? 'Fail' : 'Hatalı'}
                        </span>
                        {row.clientIp && <div className="mf-muted" style={{ fontSize: '0.72rem' }}>IP: {row.clientIp}</div>}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        {totalPages > 1 && (
          <div className="d-flex justify-content-between align-items-center pt-2">
            <span className="small mf-muted">
              {isEn ? `Page ${page} of ${totalPages}` : `Sayfa ${page} / ${totalPages}`}
            </span>
            <div className="btn-group btn-group-sm">
              <button
                type="button"
                className="btn btn-outline-secondary"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                {isEn ? 'Prev' : 'Önceki'}
              </button>
              <button
                type="button"
                className="btn btn-outline-secondary"
                disabled={page >= totalPages}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              >
                {isEn ? 'Next' : 'Sonraki'}
              </button>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
