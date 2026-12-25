import Link from 'next/link';
import { ModCardCartButton } from '@/components/mods/ModCardCartButton';
import { ModThumbnailImage } from '@/components/mods/ModThumbnailImage';
import { formatCompactNumber, formatPrice } from '@/lib/api/apiClient';
import type { ModSummary, SearchModHit } from '@/lib/api/contracts';
import type { Dictionary, Locale } from '@/lib/i18n/dictionaries';

interface ModCardProps {
  mod: ModSummary | SearchModHit;
  locale: Locale;
  dict: Dictionary;
}

export function ModCard({ mod, locale, dict }: ModCardProps) {
  const priceCents = mod.priceCents ?? 0;
  const isPaid = Boolean(mod.isPaid) && priceCents > 0;
  const averageRating = mod.averageRating ?? 0;
  const reviewCount = mod.reviewCount ?? 0;

  return (
    <article className="mf-surface mf-card-hover h-100 overflow-hidden d-flex flex-column">
      <Link href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}`} className="text-decoration-none">
        <div className="mf-mod-thumb p-3 d-flex flex-column justify-content-between">
          {mod.thumbnailUrl && (
            <>
              <ModThumbnailImage
                src={mod.thumbnailUrl}
                fallbackSrc={`/images/games/${mod.gameSlug}.jpg`}
                alt={mod.title}
                className="mf-media-cover"
              />
              <div className="mf-media-scrim" aria-hidden="true" />
            </>
          )}
          <div className="mf-media-foreground d-flex justify-content-between align-items-start gap-2">
            <span className="badge text-bg-dark bg-opacity-75">{mod.gameName}</span>
            <div className="d-flex gap-1 align-items-center">
              <span className={`badge ${isPaid ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                {isPaid ? formatPrice(priceCents, locale) : dict.common.free}
              </span>
              {mod.isAdultContent && (
                <span className="badge text-bg-danger">{dict.common.nsfwBadge}</span>
              )}
            </div>
          </div>
          <div className="mf-media-foreground d-flex gap-1 flex-wrap align-items-center">
            {mod.tags.slice(0, 3).map((tag) => (
              <span key={tag} className="badge mf-badge-accent small">
                #{tag}
              </span>
            ))}
          </div>
        </div>
      </Link>

      <div className="p-3 d-flex flex-column flex-grow-1 gap-2">
        <div className="d-flex justify-content-between align-items-start gap-2">
          <h3 className="h6 mb-0">
            <Link
              href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}`}
              className="text-decoration-none text-body"
            >
              {mod.title}
            </Link>
          </h3>
          {averageRating > 0 && (
            <span className="small text-warning flex-shrink-0" title={`${averageRating.toFixed(1)} / 5 (${reviewCount})`}>
              <i className="bi bi-star-fill me-1" aria-hidden="true" />
              {averageRating.toFixed(1)}
            </span>
          )}
        </div>
        <p className="small mf-muted mb-2 flex-grow-1">{mod.summary}</p>

        <div className="d-flex justify-content-between align-items-center small pt-2 border-top gap-2 flex-wrap" style={{ borderColor: 'var(--mf-border)' }}>
          {mod.primaryAuthorId ? (
            <div className="d-flex align-items-center gap-1 min-w-0">
              <Link
                href={`/${locale}/users/${encodeURIComponent(mod.primaryAuthorId)}`}
                className="mf-muted text-decoration-none text-truncate"
              >
                <i className="bi bi-person me-1" aria-hidden="true" />
                {mod.authorName}
              </Link>
              <Link
                href={`/${locale}/messages?to=${encodeURIComponent(mod.primaryAuthorId)}`}
                className="btn btn-link btn-sm p-0 ms-1 mf-muted text-decoration-none flex-shrink-0"
                aria-label={locale === 'en' ? 'Send message' : 'Mesaj gönder'}
                title={locale === 'en' ? 'Send message' : 'Mesaj gönder'}
              >
                <i className="bi bi-chat-dots" aria-hidden="true" />
              </Link>
            </div>
          ) : (
            <span className="mf-muted text-truncate">
              <i className="bi bi-person me-1" aria-hidden="true" />
              {mod.authorName}
            </span>
          )}
          <div className="d-flex align-items-center gap-2">
            <span title={dict.common.endorsements}>
              <i className="bi bi-hand-thumbs-up text-warning me-1" aria-hidden="true" />
              {formatCompactNumber(mod.endorsementCount)}
            </span>
            <span title={dict.common.uniqueDownloads}>
              <i className="bi bi-download text-info me-1" aria-hidden="true" />
              {formatCompactNumber(mod.uniqueDownloads)}
            </span>
            {isPaid && (
              <ModCardCartButton
                item={{
                  id: `mod-${mod.id}`,
                  kind: 'mod',
                  modId: mod.id,
                  gameSlug: mod.gameSlug,
                  modSlug: mod.slug,
                  title: mod.title,
                  priceCents,
                  thumbnailUrl: mod.thumbnailUrl,
                  authorName: mod.authorName,
                }}
                addLabel={`+ ${dict.common.addToCartShort}`}
                addedLabel={dict.common.inCart}
                ownedLabel={dict.common.inLibrary}
                locale={locale}
              />
            )}
          </div>
        </div>
      </div>
    </article>
  );
}
