'use client';

import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { NotificationItem, PagedResponse } from '@/lib/api/contracts';

export default function NotificationsPage() {
  const { user, showToast } = useAppAuth();
  const [items, setItems] = useState<NotificationItem[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const res = await apiFetch<PagedResponse<NotificationItem>>(API_ROUTES.notifications);
      setItems(res.items);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Bildirimler alınamadı.');
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    if (user) void load();
    else setIsLoading(false);
  }, [user, load]);

  if (!user) {
    return <EmptyState title="Bildirimler" hint="Bildirimlerinizi görmek için giriş yapın." icon="bi-bell" />;
  }

  const handleReadAll = async () => {
    await apiFetch(`${API_ROUTES.notifications}/read-all`, { method: 'POST' });
    setItems((prev) => prev.map((n) => ({ ...n, isRead: true })));
    showToast('Tümü okundu olarak işaretlendi.');
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex justify-content-between align-items-center">
        <h1 className="h3 mb-0">Bildirimler</h1>
        {items.some((i) => !i.isRead) && (
          <button type="button" className="btn btn-outline-secondary btn-sm" onClick={handleReadAll}>
            Tümünü Okundu İşaretle
          </button>
        )}
      </div>
      {error && <ErrorAlert title="Hata" message={error} onRetry={load} />}
      {isLoading ? (
        <LoadingSkeleton rows={4} variant="list" />
      ) : items.length === 0 ? (
        <EmptyState title="Bildirim yok" hint="Takip ettiğiniz modlardan güncelleme geldiğinde burada görünür." icon="bi-bell-slash" />
      ) : (
        <div className="d-flex flex-column gap-2">
          {items.map((n) => (
            <div key={n.id} className={`mf-surface p-3 ${n.isRead ? 'opacity-75' : 'border-warning'}`}>
              <div className="fw-semibold">{n.title}</div>
              <div className="small mf-muted">{n.message}</div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
