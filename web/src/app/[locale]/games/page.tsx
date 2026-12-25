import Link from 'next/link';
import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { GameSummary, PagedResponse } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function GamesPage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale: rawLocale } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  let games: GameSummary[] = [];
  let loadError: string | null = null;

  try {
    const res = await serverApiFetch<PagedResponse<GameSummary>>(`${API_ROUTES.games}?pageSize=50`, locale);
    games = res.items;
  } catch (error) {
    loadError = error instanceof Error ? error.message : dict.common.errorTitle;
  }

  return (
    <div className="d-flex flex-column gap-4">
      <div>
        <h1 className="h3 mb-1">{dict.nav.games}</h1>
        <p className="mf-muted mb-0">{dict.tagline}</p>
      </div>

      {loadError && <ErrorAlert title={dict.common.errorTitle} message={loadError} />}

      {games.length === 0 && !loadError ? (
        <EmptyState title={dict.common.emptyTitle} hint={dict.common.emptyHint} icon="bi-controller" />
      ) : (
        <div className="row g-3">
          {games.map((game) => (
            <div key={game.id} className="col-12 col-sm-6 col-lg-4">
              <Link href={`/${locale}/games/${game.slug}`} className="text-decoration-none">
                <article className="mf-surface mf-card-hover overflow-hidden h-100">
                  <div className="mf-game-banner p-3 d-flex flex-column justify-content-end">
                    {game.coverImageUrl && (
                      <>
                        <img
                          src={game.coverImageUrl}
                          alt={game.name}
                          className="mf-media-cover"
                          loading="lazy"
                        />
                        <div className="mf-media-scrim" aria-hidden="true" />
                      </>
                    )}
                    <div className="mf-media-foreground d-flex flex-column">
                      <span className="badge text-bg-dark bg-opacity-75 align-self-start mb-1">
                        {game.genre ?? 'Game'} {game.releaseYear ? `• ${game.releaseYear}` : ''}
                      </span>
                      <h2 className="h5 text-white mb-0">{game.name}</h2>
                    </div>
                  </div>
                  <div className="p-3">
                    <p className="small mf-muted mb-2">{game.description}</p>
                    <div className="d-flex gap-3 small mf-muted">
                      <span>{game.categoryCount} kategori</span>
                      <span>{game.versionCount} sürüm</span>
                    </div>
                  </div>
                </article>
              </Link>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
