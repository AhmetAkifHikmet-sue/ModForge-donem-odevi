'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { CreatorPlayerDto, PagedResponse } from '@/lib/api/contracts';

export default function StudioMessagesPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();

  const [players, setPlayers] = useState<CreatorPlayerDto[]>([]);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [sendToAll, setSendToAll] = useState(false);
  const [notifTitle, setNotifTitle] = useState('');
  const [notifMessage, setNotifMessage] = useState('');
  const [linkUrl, setLinkUrl] = useState('');
  const [isSending, setIsSending] = useState(false);

  const loadPlayers = useCallback(async (signal?: AbortSignal) => {
    setIsLoading(true);
    setError(null);
    try {
      const qs = new URLSearchParams({
        search: search.trim(),
        page: String(page),
        pageSize: '12',
      });
      const res = await apiFetch<PagedResponse<CreatorPlayerDto>>(
        `${API_ROUTES.creatorPlayers.list}?${qs.toString()}`,
        { locale, signal }
      );
      setPlayers(res.items);
      setTotalPages(Math.max(1, res.totalPages));
      setTotalCount(res.totalCount);
    } catch (err) {
      if (err instanceof Error && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : isEn ? 'Could not load players.' : 'Oyuncular alınamadı.');
    } finally {
      setIsLoading(false);
    }
  }, [search, page, locale, isEn]);

  useEffect(() => {
    if (!user) {
      setIsLoading(false);
      return;
    }
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadPlayers(controller.signal), 200);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [user, loadPlayers]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'Bulk Player Messaging' : 'Oyunculara Toplu Mesaj'}
        hint={isEn ? 'Sign in as a creator to notify your players.' : 'Oyuncularınıza bildirim göndermek için giriş yapın.'}
        icon="bi-megaphone"
      />
    );
  }

  const toggleSelect = (userId: string) => {
    setSelectedIds((prev) =>
      prev.includes(userId) ? prev.filter((id) => id !== userId) : [...prev, userId]
    );
  };

  const selectAllVisible = () => {
    const visibleIds = players.map((p) => p.userId);
    setSelectedIds((prev) => Array.from(new Set([...prev, ...visibleIds])));
  };

  const clearSelection = () => {
    setSelectedIds([]);
    setSendToAll(false);
  };

  const handleSend = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!sendToAll && selectedIds.length === 0) {
      showToast(
        isEn ? 'Select at least one player or toggle Send to All.' : 'En az bir oyuncu seçin veya Tümüne Gönder seçeneğini açın.',
        'warning'
      );
      return;
    }
    setIsSending(true);
    try {
      await apiFetch(API_ROUTES.creatorPlayers.notify, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          title: notifTitle.trim(),
          message: notifMessage.trim(),
          sendToAll,
          targetUserIds: sendToAll ? null : selectedIds,
          linkUrl: linkUrl.trim() || null,
        }),
      });
      setNotifTitle('');
      setNotifMessage('');
      setLinkUrl('');
      clearSelection();
      showToast(
        isEn ? 'Notification dispatched via SignalR + DB!' : 'Bildirim SignalR + veritabanı üzerinden gönderildi!',
        'success'
      );
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Send failed.' : 'Gönderim başarısız.', 'danger');
    } finally {
      setIsSending(false);
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <Link href={`/${locale}/studio`} className="small text-decoration-none d-inline-block mb-1">
            <i className="bi bi-arrow-left me-1" aria-hidden="true" />
            {isEn ? 'Back to Studio' : 'Stüdyoya Dön'}
          </Link>
          <h1 className="h3 mb-0">{isEn ? 'Bulk Player Messaging' : 'Oyunculara Toplu Bildirim & Mesaj'}</h1>
        </div>
        <span className="badge mf-badge-accent">{totalCount} {isEn ? 'players' : 'oyuncu'}</span>
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadPlayers()} />}

      <div className="row g-4">
        <div className="col-12 col-lg-7 d-flex flex-column gap-3">
          <div className="mf-surface p-3 d-flex flex-column gap-3">
            <div className="d-flex flex-wrap gap-2 align-items-center">
              <div className="flex-grow-1">
                <label htmlFor="playerSearch" className="visually-hidden">{isEn ? 'Search players' : 'Oyuncu ara'}</label>
                <input
                  id="playerSearch"
                  type="search"
                  className="form-control form-control-sm"
                  placeholder={isEn ? 'Search by name or username...' : 'İsim veya kullanıcı adına göre ara...'}
                  value={search}
                  onChange={(e) => {
                    setSearch(e.target.value);
                    setPage(1);
                  }}
                />
              </div>
              <button type="button" className="btn btn-outline-warning btn-sm" onClick={selectAllVisible} disabled={players.length === 0}>
                {isEn ? 'Select All' : 'Tümünü Seç'}
              </button>
              <button type="button" className="btn btn-outline-secondary btn-sm" onClick={clearSelection}>
                {isEn ? 'Clear' : 'Temizle'}
              </button>
            </div>

            {isLoading ? (
              <LoadingSkeleton rows={5} variant="list" />
            ) : players.length === 0 ? (
              <EmptyState
                title={isEn ? 'No players found' : 'Oyuncu bulunamadı'}
                hint={isEn ? 'Players who follow or buy your mods will appear here.' : 'Modlarınızı takip eden veya satın alan oyuncular burada görünür.'}
                icon="bi-people"
              />
            ) : (
              <div className="table-responsive">
                <table className="table table-sm align-middle mb-0">
                  <thead>
                    <tr>
                      <th style={{ width: 36 }} aria-label="Select" />
                      <th>{isEn ? 'Player' : 'Oyuncu'}</th>
                      <th className="text-center">{isEn ? 'Follower' : 'Takipçi'}</th>
                      <th className="text-center">{isEn ? 'Owned' : 'Satın Alma'}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {players.map((player) => {
                      const isSelected = sendToAll || selectedIds.includes(player.userId);
                      return (
                        <tr key={player.userId}>
                          <td>
                            <input
                              type="checkbox"
                              className="form-check-input"
                              checked={isSelected}
                              disabled={sendToAll}
                              aria-label={player.displayName}
                              onChange={() => toggleSelect(player.userId)}
                            />
                          </td>
                          <td>
                            <div className="d-flex align-items-center gap-2">
                              <span
                                className={player.isOnline ? 'mf-online-dot flex-shrink-0' : 'mf-offline-dot flex-shrink-0'}
                                title={player.isOnline ? 'Online' : 'Offline'}
                              />
                              <div>
                                <div className="fw-semibold small">{player.displayName}</div>
                                <div className="small mf-muted">@{player.userName}</div>
                              </div>
                            </div>
                          </td>
                          <td className="text-center">
                            <span className={`badge ${player.isFollower ? 'mf-badge-accent' : 'text-bg-secondary'}`}>
                              {player.isFollower ? (isEn ? 'Yes' : 'Evet') : (isEn ? 'No' : 'Hayır')}
                            </span>
                          </td>
                          <td className="text-center">
                            <span className="badge mf-badge-clean">{player.ownedModCount}</span>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}

            {totalPages > 1 && (
              <div className="d-flex justify-content-between align-items-center pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  ← {isEn ? 'Prev' : 'Önceki'}
                </button>
                <span className="small mf-muted">{page} / {totalPages}</span>
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  disabled={page >= totalPages}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  {isEn ? 'Next' : 'Sonraki'} →
                </button>
              </div>
            )}
          </div>
        </div>

        <div className="col-12 col-lg-5">
          <form onSubmit={handleSend} className="mf-surface p-4 d-flex flex-column gap-3">
            <h2 className="h5 mb-0">
              <i className="bi bi-send text-warning me-2" aria-hidden="true" />
              {isEn ? 'Compose Notification' : 'Bildirim Oluştur'}
            </h2>

            <div className="form-check form-switch mf-elevated p-2 ps-5 rounded">
              <input
                id="sendToAllToggle"
                type="checkbox"
                className="form-check-input"
                checked={sendToAll}
                onChange={(e) => setSendToAll(e.target.checked)}
              />
              <label htmlFor="sendToAllToggle" className="form-check-label small fw-semibold">
                {isEn ? `Send to All Players (${totalCount})` : `Tüm Oyunculara Gönder (${totalCount})`}
              </label>
            </div>

            {!sendToAll && (
              <div className="small mf-muted">
                {isEn ? `Selected recipients: ${selectedIds.length}` : `Seçili alıcı sayısı: ${selectedIds.length}`}
              </div>
            )}

            <div>
              <label htmlFor="notifTitle" className="form-label small">{isEn ? 'Title' : 'Başlık'}</label>
              <input
                id="notifTitle"
                type="text"
                className="form-control"
                placeholder={isEn ? 'v2.0 Major Update Released!' : 'v2.0 Büyük Güncelleme Yayınlandı!'}
                value={notifTitle}
                onChange={(e) => setNotifTitle(e.target.value)}
                required
              />
            </div>

            <div>
              <label htmlFor="notifMessage" className="form-label small">{isEn ? 'Message' : 'Mesaj'}</label>
              <textarea
                id="notifMessage"
                className="form-control"
                rows={4}
                value={notifMessage}
                onChange={(e) => setNotifMessage(e.target.value)}
                required
              />
            </div>

            <div>
              <label htmlFor="notifLink" className="form-label small">{isEn ? 'Link URL (optional)' : 'Bağlantı URL (opsiyonel)'}</label>
              <input
                id="notifLink"
                type="text"
                className="form-control form-control-sm"
                placeholder={`/${locale}/games/...`}
                value={linkUrl}
                onChange={(e) => setLinkUrl(e.target.value)}
              />
            </div>

            <button
              type="submit"
              className="btn mf-btn-accent"
              disabled={isSending || (!sendToAll && selectedIds.length === 0)}
            >
              {isSending
                ? isEn ? 'Sending...' : 'Gönderiliyor...'
                : isEn ? 'Dispatch Notification' : 'Bildirimi Gönder'}
            </button>
          </form>
        </div>
      </div>
    </div>
  );
}
