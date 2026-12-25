'use client';

import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { UserScreenshotDto } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { isSafeHttpUrl } from '@/lib/playerHelpers';

interface ModScreenshotsTabProps {
  modId: string;
  locale: Locale;
}

export function ModScreenshotsTab({ modId, locale }: ModScreenshotsTabProps) {
  const { user, showToast } = useAppAuth();
  const isEn = locale === 'en';

  const [screenshots, setScreenshots] = useState<UserScreenshotDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const [imageUrl, setImageUrl] = useState('');
  const [caption, setCaption] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);

  const [lightboxIndex, setLightboxIndex] = useState<number | null>(null);

  const loadScreenshots = useCallback(
    async (signal?: AbortSignal) => {
      setIsLoading(true);
      setErrorMessage(null);
      try {
        const list = await apiFetch<UserScreenshotDto[]>(
          `${API_ROUTES.mods}/${modId}/screenshots`,
          { locale, skipAuth: true, signal }
        );
        setScreenshots(Array.isArray(list) ? list : []);
      } catch (error) {
        if (error instanceof Error && error.name === 'AbortError') return;
        setErrorMessage(
          error instanceof Error
            ? error.message
            : isEn
              ? 'Could not load screenshots.'
              : 'Ekran görüntüleri yüklenemedi.'
        );
      } finally {
        setIsLoading(false);
      }
    },
    [modId, locale, isEn]
  );

  useEffect(() => {
    const controller = new AbortController();
    void loadScreenshots(controller.signal);
    return () => controller.abort();
  }, [loadScreenshots]);

  const safeScreenshots = screenshots.filter((shot) => isSafeHttpUrl(shot.imageUrl));
  const activeShot = lightboxIndex !== null ? safeScreenshots[lightboxIndex] ?? null : null;

  useEffect(() => {
    if (lightboxIndex === null) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setLightboxIndex(null);
      } else if (event.key === 'ArrowRight' && safeScreenshots.length > 1) {
        setLightboxIndex((prev) => (prev === null ? null : (prev + 1) % safeScreenshots.length));
      } else if (event.key === 'ArrowLeft' && safeScreenshots.length > 1) {
        setLightboxIndex((prev) =>
          prev === null ? null : (prev - 1 + safeScreenshots.length) % safeScreenshots.length
        );
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [lightboxIndex, safeScreenshots.length]);

  const handleAddScreenshot = async (event: React.FormEvent) => {
    event.preventDefault();
    const trimmedUrl = imageUrl.trim();
    if (!isSafeHttpUrl(trimmedUrl)) {
      showToast(
        isEn
          ? 'Please enter a valid http:// or https:// image URL.'
          : 'Lütfen geçerli bir http:// veya https:// görsel adresi girin.',
        'warning'
      );
      return;
    }

    setIsSubmitting(true);
    try {
      const created = await apiFetch<UserScreenshotDto>(
        `${API_ROUTES.mods}/${modId}/screenshots`,
        {
          method: 'POST',
          locale,
          body: JSON.stringify({ imageUrl: trimmedUrl, caption: caption.trim() }),
        }
      );
      setScreenshots((prev) => [created, ...prev]);
      setImageUrl('');
      setCaption('');
      showToast(isEn ? 'Screenshot added!' : 'Ekran görüntüsü eklendi!', 'success');
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not add screenshot.'
            : 'Ekran görüntüsü eklenemedi.',
        'danger'
      );
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      {user ? (
        <form onSubmit={handleAddScreenshot} className="mf-elevated p-3 d-flex flex-column gap-2">
          <h2 className="h6 mb-1 d-flex align-items-center gap-2">
            <i className="bi bi-camera text-warning" aria-hidden="true" />
            <span>{isEn ? 'Share a Screenshot' : 'Ekran Görüntüsü Paylaş'}</span>
          </h2>
          <div className="row g-2">
            <div className="col-12 col-md-6">
              <label htmlFor="shotUrl" className="visually-hidden">
                {isEn ? 'Image URL' : 'Görsel URL'}
              </label>
              <input
                id="shotUrl"
                type="url"
                className="form-control form-control-sm"
                placeholder="https://example.com/screenshot.jpg"
                value={imageUrl}
                onChange={(e) => setImageUrl(e.target.value)}
                required
              />
            </div>
            <div className="col-12 col-md-4">
              <label htmlFor="shotCaption" className="visually-hidden">
                {isEn ? 'Caption' : 'Açıklama'}
              </label>
              <input
                id="shotCaption"
                type="text"
                className="form-control form-control-sm"
                placeholder={isEn ? 'Short caption (optional)' : 'Kısa açıklama (opsiyonel)'}
                value={caption}
                onChange={(e) => setCaption(e.target.value)}
              />
            </div>
            <div className="col-12 col-md-2">
              <button
                type="submit"
                className="btn mf-btn-accent btn-sm w-100"
                disabled={isSubmitting}
              >
                {isSubmitting ? (
                  <span className="spinner-border spinner-border-sm" aria-hidden="true" />
                ) : isEn ? (
                  'Add'
                ) : (
                  'Ekle'
                )}
              </button>
            </div>
          </div>
        </form>
      ) : (
        <p className="small mf-muted mb-0">
          {isEn
            ? 'Sign in to share your in-game screenshots.'
            : 'Oyun içi ekran görüntülerini paylaşmak için giriş yapın.'}
        </p>
      )}

      {errorMessage && (
        <ErrorAlert
          title={isEn ? 'Error' : 'Hata'}
          message={errorMessage}
          retryLabel={isEn ? 'Retry' : 'Tekrar Dene'}
          onRetry={() => void loadScreenshots()}
        />
      )}

      {isLoading ? (
        <LoadingSkeleton rows={3} />
      ) : safeScreenshots.length === 0 && !errorMessage ? (
        <EmptyState
          title={isEn ? 'No screenshots yet' : 'Henüz ekran görüntüsü yok'}
          hint={
            isEn
              ? 'Be the first player to showcase how this mod looks in-game!'
              : 'Bu modun oyun içindeki görünümünü ilk paylaşan oyuncu sen ol!'
          }
          icon="bi-images"
        />
      ) : (
        <div className="row g-3">
          {safeScreenshots.map((shot, idx) => (
            <div key={shot.id} className="col-12 col-sm-6 col-lg-4">
              <figure className="mb-0 d-flex flex-column gap-1">
                <button
                  type="button"
                  className="mf-screenshot-card"
                  aria-label={shot.caption || (isEn ? `Open screenshot ${idx + 1}` : `Ekran görüntüsünü aç ${idx + 1}`)}
                  onClick={() => setLightboxIndex(idx)}
                >
                  <img src={shot.imageUrl} alt={shot.caption || `Screenshot ${idx + 1}`} loading="lazy" />
                </button>
                <figcaption className="small d-flex justify-content-between gap-2 px-1">
                  <span className="text-truncate">{shot.caption || (isEn ? 'Screenshot' : 'Ekran Görüntüsü')}</span>
                  <span className="mf-muted flex-shrink-0">{shot.authorNameSnapshot}</span>
                </figcaption>
              </figure>
            </div>
          ))}
        </div>
      )}

      {activeShot && lightboxIndex !== null && (
        <>
          <div
            className="mf-overlay-backdrop"
            onClick={() => setLightboxIndex(null)}
            aria-hidden="true"
          />
          <div
            className="mf-lightbox-panel p-3 d-flex flex-column gap-3"
            role="dialog"
            aria-modal="true"
            aria-label={activeShot.caption || (isEn ? 'Screenshot preview' : 'Ekran görüntüsü önizleme')}
          >
            <div className="d-flex justify-content-between align-items-center gap-2">
              <div className="min-w-0">
                <div className="fw-semibold small text-truncate">
                  {activeShot.caption || (isEn ? 'User Screenshot' : 'Kullanıcı Ekran Görüntüsü')}
                </div>
                <div className="small mf-muted">
                  {activeShot.authorNameSnapshot} • {lightboxIndex + 1} / {safeScreenshots.length}
                </div>
              </div>
              <button
                type="button"
                className="btn-close"
                aria-label={isEn ? 'Close lightbox' : 'Önizlemeyi kapat'}
                onClick={() => setLightboxIndex(null)}
              />
            </div>

            <img
              src={activeShot.imageUrl}
              alt={activeShot.caption || 'Screenshot preview'}
              className="mf-lightbox-img"
            />

            {safeScreenshots.length > 1 && (
              <div className="d-flex justify-content-between align-items-center">
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  onClick={() =>
                    setLightboxIndex((lightboxIndex - 1 + safeScreenshots.length) % safeScreenshots.length)
                  }
                >
                  <i className="bi bi-chevron-left me-1" aria-hidden="true" />
                  {isEn ? 'Previous' : 'Önceki'}
                </button>
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  onClick={() => setLightboxIndex((lightboxIndex + 1) % safeScreenshots.length)}
                >
                  {isEn ? 'Next' : 'Sonraki'}
                  <i className="bi bi-chevron-right ms-1" aria-hidden="true" />
                </button>
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
