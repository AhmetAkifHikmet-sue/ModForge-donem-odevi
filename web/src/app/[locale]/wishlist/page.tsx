'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth, useCart } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatCompactNumber, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type {
  FollowDetailsResponse,
  FollowedAuthorDetailDto,
  FollowedModDetailDto,
} from '@/lib/api/contracts';
import { getInitials, isSafeHttpUrl } from '@/lib/playerHelpers';

export default function WishlistPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, isHydrated, showToast } = useAppAuth();
  const { addItem, hasItem, openCart } = useCart();

  const [mods, setMods] = useState<FollowedModDetailDto[]>([]);
  const [authors, setAuthors] = useState<FollowedAuthorDetailDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [busyKey, setBusyKey] = useState<string | null>(null);

  const loadFollows = useCallback(
    async (signal?: AbortSignal) => {
      setIsLoading(true);
      setErrorMessage(null);
      try {
        const res = await apiFetch<FollowDetailsResponse>(`${API_ROUTES.follows}/details`, {
          locale,
          signal,
        });
        setMods(Array.isArray(res?.mods) ? res.mods : []);
        setAuthors(Array.isArray(res?.authors) ? res.authors : []);
      } catch (error) {
        if (error instanceof Error && error.name === 'AbortError') return;
        setErrorMessage(
          error instanceof Error
            ? error.message
            : isEn
              ? 'Could not load your wishlist.'
              : 'Takip listeniz yüklenemedi.'
        );
      } finally {
        setIsLoading(false);
      }
    },
    [locale, isEn]
  );

  useEffect(() => {
    if (!isHydrated) return;
    if (!user) {
      setIsLoading(false);
      return;
    }
    const controller = new AbortController();
    void loadFollows(controller.signal);
    return () => controller.abort();
  }, [isHydrated, user, loadFollows]);

  const handleUnfollowMod = async (modId: string) => {
    const key = `mod-${modId}`;
    setBusyKey(key);
    try {
      await apiFetch<{ isFollowing: boolean }>(`${API_ROUTES.follows}/toggle`, {
        method: 'POST',
        locale,
        body: JSON.stringify({ targetType: 1, targetId: modId }),
      });
      setMods((prev) => prev.filter((item) => item.modId !== modId));
      showToast(isEn ? 'Removed from wishlist.' : 'Takip listesinden çıkarıldı.', 'info');
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not update follow state.'
            : 'Takip durumu güncellenemedi.',
        'danger'
      );
    } finally {
      setBusyKey(null);
    }
  };

  const handleUnfollowAuthor = async (authorId: string) => {
    const key = `author-${authorId}`;
    setBusyKey(key);
    try {
      await apiFetch<{ isFollowing: boolean }>(`${API_ROUTES.follows}/toggle`, {
        method: 'POST',
        locale,
        body: JSON.stringify({ targetType: 2, targetId: authorId }),
      });
      setAuthors((prev) => prev.filter((item) => item.userId !== authorId));
      showToast(isEn ? 'Unfollowed author.' : 'Yazar takibi bırakıldı.', 'info');
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not update follow state.'
            : 'Takip durumu güncellenemedi.',
        'danger'
      );
    } finally {
      setBusyKey(null);
    }
  };

  if (!isHydrated || isLoading) {
    return (
      <div className="d-flex flex-column gap-4">
        <h1 className="h3 mb-0">{isEn ? 'Wishlist & Follows' : 'Takip / İstek Listesi'}</h1>
        <LoadingSkeleton rows={6} />
      </div>
    );
  }

  if (!user) {
    return (
      <div className="d-flex flex-column gap-3">
        <EmptyState
          title={isEn ? 'Sign in to view your Wishlist' : 'Takip listeniz için giriş yapın'}
          hint={
            isEn
              ? 'Follow your favorite mods and creators to track updates and quickly add paid mods to your cart.'
              : 'Güncellemeleri takip etmek ve ücretli modları hızlıca sepete eklemek için giriş yapın.'
          }
          icon="bi-heart"
        />
        <div className="text-center">
          <Link href={`/${locale}/auth/login`} className="btn mf-btn-accent">
            {isEn ? 'Sign In' : 'Giriş Yap'}
          </Link>
        </div>
      </div>
    );
  }

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-1 d-flex align-items-center gap-2">
            <i className="bi bi-heart-fill text-warning" aria-hidden="true" />
            <span>{isEn ? 'Wishlist & Follows' : 'Takip / İstek Listesi'}</span>
          </h1>
          <p className="mf-muted small mb-0">
            {isEn
              ? 'Your followed mods and creators in one place.'
              : 'Takip ettiğin modlar ve favori mod üreticilerin tek yerde.'}
          </p>
        </div>
        <div className="d-flex gap-2">
          <span className="badge mf-badge-accent">{mods.length} {isEn ? 'mods' : 'mod'}</span>
          <span className="badge mf-badge-clean">{authors.length} {isEn ? 'authors' : 'yazar'}</span>
        </div>
      </div>

      {errorMessage && (
        <ErrorAlert
          title={isEn ? 'Could not load list' : 'Liste yüklenemedi'}
          message={errorMessage}
          retryLabel={isEn ? 'Try Again' : 'Tekrar Dene'}
          onRetry={() => void loadFollows()}
        />
      )}

      {!errorMessage && mods.length === 0 && authors.length === 0 ? (
        <EmptyState
          title={isEn ? 'Your wishlist is empty' : 'Takip listeniz henüz boş'}
          hint={
            isEn
              ? 'Click "Follow" on any mod page or author profile to track them here.'
              : 'Herhangi bir mod sayfasında veya yazar profilinde "Takip Et" butonuna tıklayın.'
          }
          icon="bi-heartbreak"
        />
      ) : (
        <>
          <section className="d-flex flex-column gap-3">
            <h2 className="h5 mb-0">{isEn ? 'Followed Mods' : 'Takip Edilen Modlar'} ({mods.length})</h2>
            {mods.length === 0 ? (
              <p className="small mf-muted mb-0">
                {isEn ? 'You are not following any mods yet.' : 'Henüz takip ettiğiniz mod yok.'}
              </p>
            ) : (
              <div className="row g-3">
                {mods.map((mod) => {
                  const isPaid = mod.isPaid && mod.priceCents > 0;
                  const cartId = `mod-${mod.modId}`;
                  const isInCart = hasItem(cartId);
                  return (
                    <div key={mod.modId} className="col-12 col-md-6 col-xl-4">
                      <article className="mf-surface mf-card-hover overflow-hidden h-100 d-flex flex-column">
                        <Link
                          href={`/${locale}/games/${mod.gameSlug}/mods/${mod.modSlug}`}
                          className="text-decoration-none"
                        >
                          <div className="mf-recent-thumb">
                            {mod.thumbnailUrl && isSafeHttpUrl(mod.thumbnailUrl) ? (
                              <img
                                src={mod.thumbnailUrl}
                                alt={mod.title}
                                className="mf-media-cover"
                                loading="lazy"
                              />
                            ) : (
                              <div className="w-100 h-100 d-flex align-items-center justify-content-center">
                                <i className="bi bi-box fs-2 mf-muted" aria-hidden="true" />
                              </div>
                            )}
                            <div className="mf-media-scrim" aria-hidden="true" />
                            <span className="badge text-bg-dark bg-opacity-75 position-absolute top-0 start-0 m-2 small">
                              {mod.gameName}
                            </span>
                            <span
                              className={`badge position-absolute top-0 end-0 m-2 small ${isPaid ? 'mf-badge-paid' : 'mf-badge-clean'}`}
                            >
                              {isPaid ? formatPrice(mod.priceCents, locale) : isEn ? 'Free' : 'Ücretsiz'}
                            </span>
                          </div>
                        </Link>

                        <div className="p-3 d-flex flex-column gap-2 flex-grow-1">
                          <h3 className="h6 mb-0">
                            <Link
                              href={`/${locale}/games/${mod.gameSlug}/mods/${mod.modSlug}`}
                              className="text-decoration-none text-body"
                            >
                              {mod.title}
                            </Link>
                          </h3>
                          <div className="d-flex gap-3 small mf-muted">
                            <span>
                              <i className="bi bi-star-fill text-warning me-1" aria-hidden="true" />
                              {mod.averageRating > 0 ? mod.averageRating.toFixed(1) : '-'} ({mod.reviewCount})
                            </span>
                            <span>
                              <i className="bi bi-hand-thumbs-up text-info me-1" aria-hidden="true" />
                              {formatCompactNumber(mod.endorsementCount)}
                            </span>
                          </div>

                          <div className="d-flex flex-wrap gap-2 mt-auto pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
                            <Link
                              href={`/${locale}/games/${mod.gameSlug}/mods/${mod.modSlug}`}
                              className="btn btn-outline-light btn-sm flex-grow-1"
                            >
                              {isEn ? 'View' : 'İncele'}
                            </Link>
                            {isPaid && (
                              <button
                                type="button"
                                className={`btn btn-sm ${isInCart ? 'btn-success' : 'mf-btn-accent'}`}
                                onClick={() =>
                                  isInCart
                                    ? openCart()
                                    : addItem({
                                        id: cartId,
                                        kind: 'mod',
                                        modId: mod.modId,
                                        gameSlug: mod.gameSlug,
                                        modSlug: mod.modSlug,
                                        title: mod.title,
                                        priceCents: mod.priceCents,
                                        thumbnailUrl: mod.thumbnailUrl,
                                      })
                                }
                              >
                                <i className={`bi ${isInCart ? 'bi-cart-check' : 'bi-cart-plus'} me-1`} aria-hidden="true" />
                                {isInCart ? (isEn ? 'In Cart' : 'Sepette') : isEn ? 'Add' : 'Sepet'}
                              </button>
                            )}
                            <button
                              type="button"
                              className="btn btn-outline-danger btn-sm"
                              disabled={busyKey === `mod-${mod.modId}`}
                              aria-label={isEn ? `Unfollow ${mod.title}` : `${mod.title} takibini bırak`}
                              onClick={() => void handleUnfollowMod(mod.modId)}
                            >
                              <i className="bi bi-heartbreak" aria-hidden="true" />
                            </button>
                          </div>
                        </div>
                      </article>
                    </div>
                  );
                })}
              </div>
            )}
          </section>

          <section className="d-flex flex-column gap-3">
            <h2 className="h5 mb-0">{isEn ? 'Followed Authors' : 'Takip Edilen Yazarlar'} ({authors.length})</h2>
            {authors.length === 0 ? (
              <p className="small mf-muted mb-0">
                {isEn ? 'You are not following any authors yet.' : 'Henüz takip ettiğiniz yazar yok.'}
              </p>
            ) : (
              <div className="row g-3">
                {authors.map((author) => (
                  <div key={author.userId} className="col-12 col-sm-6 col-lg-4">
                    <div className="mf-surface p-3 h-100 d-flex align-items-center gap-3">
                      {author.avatarUrl && isSafeHttpUrl(author.avatarUrl) ? (
                        <img
                          src={author.avatarUrl}
                          alt={author.displayName}
                          className="rounded-circle object-fit-cover flex-shrink-0"
                          style={{ width: 48, height: 48 }}
                        />
                      ) : (
                        <span className="mf-avatar-circle" style={{ width: 48, height: 48 }}>
                          {getInitials(author.displayName)}
                        </span>
                      )}
                      <div className="flex-grow-1 min-w-0">
                        <Link
                          href={`/${locale}/users/${author.userId}`}
                          className="fw-semibold text-body text-decoration-none d-inline-flex align-items-center gap-1 text-truncate"
                        >
                          <span className="text-truncate">{author.displayName}</span>
                          {author.isVerifiedAuthor && (
                            <i className="bi bi-patch-check-fill text-info flex-shrink-0" aria-label={isEn ? 'Verified Author' : 'Doğrulanmış Yazar'} />
                          )}
                        </Link>
                        <div className="small mf-muted text-truncate">@{author.userName}</div>
                      </div>
                      <button
                        type="button"
                        className="btn btn-outline-danger btn-sm flex-shrink-0"
                        disabled={busyKey === `author-${author.userId}`}
                        aria-label={isEn ? `Unfollow ${author.displayName}` : `${author.displayName} takibini bırak`}
                        onClick={() => void handleUnfollowAuthor(author.userId)}
                      >
                        <i className="bi bi-person-dash" aria-hidden="true" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        </>
      )}
    </div>
  );
}
