'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES } from '@/lib/api/constants';
import type { LibraryItemDto, ModDetail } from '@/lib/api/contracts';

export default function LibraryPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();

  const [items, setItems] = useState<LibraryItemDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [downloadingId, setDownloadingId] = useState<string | null>(null);

  const loadLibrary = useCallback(async (signal?: AbortSignal) => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<LibraryItemDto[]>(API_ROUTES.library, { locale, signal });
      setItems(Array.isArray(data) ? data : []);
    } catch (err) {
      if (err instanceof Error && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : isEn ? 'Could not load library.' : 'Kütüphane yüklenemedi.');
    } finally {
      setIsLoading(false);
    }
  }, [locale, isEn]);

  useEffect(() => {
    if (!user) {
      setIsLoading(false);
      return;
    }
    const controller = new AbortController();
    void loadLibrary(controller.signal);
    return () => controller.abort();
  }, [user, loadLibrary]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'My Library' : 'Kütüphanem'}
        hint={isEn ? 'Sign in to access your purchased mods.' : 'Satın aldığınız modlara erişmek için giriş yapın.'}
        icon="bi-collection-play"
      />
    );
  }

  const handleDownload = async (item: LibraryItemDto) => {
    setDownloadingId(item.id);
    try {
      const mod = await apiFetch<ModDetail>(`${API_ROUTES.mods}/${item.modId}`, { locale });
      const primaryFile = mod.files.find((f) => f.isPrimary) ?? mod.files[0];
      if (!primaryFile) {
        showToast(isEn ? 'No primary archive available yet.' : 'Henüz indirilebilir birincil arşiv bulunmuyor.', 'warning');
        return;
      }
      const link = await apiFetch<{ downloadUrl: string; fileName: string }>(
        `${API_ROUTES.files}/${primaryFile.id}/download-link`,
        { method: 'POST', locale }
      );
      const target = link.downloadUrl.startsWith('http') ? link.downloadUrl : `${API_BASE_URL}${link.downloadUrl}`;
      window.open(target, '_blank', 'noopener,noreferrer');
      showToast(`${link.fileName} ${isEn ? 'download ready.' : 'indirme bağlantısı hazır.'}`);
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Download failed.' : 'İndirme başarısız.', 'danger');
    } finally {
      setDownloadingId(null);
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-0">{isEn ? 'My Library' : 'Kütüphanem'}</h1>
          <p className="small mf-muted mb-0">
            {isEn ? 'Your licensed premium mods and download access.' : 'Lisanslı ücretli modlarınız ve doğrudan indirme erişiminiz.'}
          </p>
        </div>
        <Link href={`/${locale}/orders`} className="btn btn-outline-secondary btn-sm">
          <i className="bi bi-receipt me-1" aria-hidden="true" />
          {isEn ? 'Order History' : 'Siparişlerim'}
        </Link>
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadLibrary()} />}

      {isLoading ? (
        <LoadingSkeleton rows={6} variant="cards" />
      ) : items.length === 0 ? (
        <EmptyState
          title={isEn ? 'Your library is empty' : 'Kütüphaneniz henüz boş'}
          hint={isEn ? 'Explore paid mods or discounted ModPacks to build your library.' : 'Ücretli modları veya indirimli ModPaketlerini keşfedin.'}
          icon="bi-bag-heart"
        />
      ) : (
        <div className="row g-3">
          {items.map((item) => {
            const isRevoked = item.isRevoked;
            const modTitle = item.title ?? item.modId.slice(0, 8);
            const modHref = item.gameSlug && item.modSlug ? `/${locale}/games/${item.gameSlug}/mods/${item.modSlug}` : null;
            return (
              <div key={item.id} className="col-12 col-md-6 col-xl-4">
                <article className={`mf-surface overflow-hidden h-100 d-flex flex-column ${isRevoked ? 'opacity-75' : ''}`}>
                  <div className="mf-mod-thumb p-3 d-flex flex-column justify-content-between">
                    {item.thumbnailUrl && (
                      <>
                        <img src={item.thumbnailUrl} alt={modTitle} className="mf-media-cover" loading="lazy" />
                        <div className="mf-media-scrim" aria-hidden="true" />
                      </>
                    )}
                    <div className="mf-media-foreground d-flex justify-content-between align-items-start gap-2">
                      <span className="badge text-bg-dark bg-opacity-75">{item.gameSlug ?? 'Mod'}</span>
                      <span className={`badge ${isRevoked ? 'text-bg-danger' : 'mf-badge-clean'}`}>
                        {isRevoked ? (isEn ? 'Revoked' : 'İptal / İade Edildi') : isEn ? 'Active License' : 'Aktif Lisans'}
                      </span>
                    </div>
                  </div>
                  <div className="p-3 d-flex flex-column gap-2 flex-grow-1">
                    <h2 className="h6 mb-0">
                      {modHref ? (
                        <Link href={modHref} className="text-decoration-none text-body">
                          {modTitle}
                        </Link>
                      ) : (
                        <span>{modTitle}</span>
                      )}
                    </h2>
                    <div className="small mf-muted">
                      {new Date(item.purchasedAtUtc).toLocaleDateString(isEn ? 'en-US' : 'tr-TR')}
                    </div>
                    {isRevoked && item.revokedAtUtc && (
                      <div className="alert alert-danger py-1 px-2 small mb-0">
                        {isEn ? 'Revoked on' : 'İptal tarihi'}: {new Date(item.revokedAtUtc).toLocaleDateString(isEn ? 'en-US' : 'tr-TR')}
                      </div>
                    )}
                    <div className="mt-auto pt-2 d-flex gap-2">
                      {modHref && (
                        <Link href={modHref} className="btn btn-outline-secondary btn-sm flex-grow-1">
                          {isEn ? 'Details' : 'Detay'}
                        </Link>
                      )}
                      {!isRevoked && (
                        <button
                          type="button"
                          className="btn mf-btn-accent btn-sm flex-grow-1"
                          disabled={downloadingId === item.id}
                          onClick={() => void handleDownload(item)}
                        >
                          <i className="bi bi-download me-1" aria-hidden="true" />
                          {downloadingId === item.id ? '...' : isEn ? 'Download' : 'İndir'}
                        </button>
                      )}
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
