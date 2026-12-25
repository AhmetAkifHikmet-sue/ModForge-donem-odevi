'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { formatPrice } from '@/lib/api/apiClient';
import type { RecentlyViewedModItem } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { clearRecentlyViewedMods, isSafeHttpUrl, loadRecentlyViewedMods } from '@/lib/playerHelpers';

interface RecentlyViewedShelfProps {
  locale: Locale;
}

export function RecentlyViewedShelf({ locale }: RecentlyViewedShelfProps) {
  const [items, setItems] = useState<RecentlyViewedModItem[]>([]);
  const isEn = locale === 'en';

  useEffect(() => {
    setItems(loadRecentlyViewedMods());
  }, []);

  if (items.length === 0) return null;

  const handleClear = () => {
    clearRecentlyViewedMods();
    setItems([]);
  };

  return (
    <section aria-label={isEn ? 'Recently Viewed Mods' : 'Son İncelediğin Modlar'}>
      <div className="d-flex justify-content-between align-items-center mb-3 gap-2">
        <h2 className="h5 mb-0 d-flex align-items-center gap-2">
          <i className="bi bi-clock-history text-warning" aria-hidden="true" />
          <span>{isEn ? 'Recently Viewed' : 'Son İncelediklerin'}</span>
        </h2>
        <button
          type="button"
          className="btn btn-outline-secondary btn-sm"
          onClick={handleClear}
        >
          <i className="bi bi-trash3 me-1" aria-hidden="true" />
          {isEn ? 'Clear' : 'Temizle'}
        </button>
      </div>

      <div className="row g-3">
        {items.map((item) => {
          const isPaid = Boolean(item.isPaid) && (item.priceCents ?? 0) > 0;
          return (
            <div key={item.id} className="col-6 col-md-4 col-lg-3">
              <Link
                href={`/${locale}/games/${item.gameSlug}/mods/${item.slug}`}
                className="text-decoration-none"
              >
                <article className="mf-surface mf-card-hover overflow-hidden h-100 d-flex flex-column">
                  <div className="mf-recent-thumb">
                    {item.thumbnailUrl && isSafeHttpUrl(item.thumbnailUrl) ? (
                      <img
                        src={item.thumbnailUrl}
                        alt={item.title}
                        className="mf-media-cover"
                        loading="lazy"
                      />
                    ) : (
                      <div className="w-100 h-100 d-flex align-items-center justify-content-center">
                        <i className="bi bi-box fs-3 mf-muted" aria-hidden="true" />
                      </div>
                    )}
                    <div className="mf-media-scrim" aria-hidden="true" />
                    <span className="badge text-bg-dark bg-opacity-75 position-absolute top-0 start-0 m-2 small">
                      {item.gameName}
                    </span>
                    <span
                      className={`badge position-absolute top-0 end-0 m-2 small ${isPaid ? 'mf-badge-paid' : 'mf-badge-clean'}`}
                    >
                      {isPaid ? formatPrice(item.priceCents ?? 0, locale) : isEn ? 'Free' : 'Ücretsiz'}
                    </span>
                  </div>
                  <div className="p-2 flex-grow-1 d-flex align-items-center">
                    <h3 className="h6 small mb-0 text-body text-truncate w-100">{item.title}</h3>
                  </div>
                </article>
              </Link>
            </div>
          );
        })}
      </div>
    </section>
  );
}
