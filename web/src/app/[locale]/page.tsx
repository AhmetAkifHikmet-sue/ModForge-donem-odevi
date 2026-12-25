import Link from 'next/link';
import { ModCard } from '@/components/mods/ModCard';
import { RecentlyViewedShelf } from '@/components/mods/RecentlyViewedShelf';
import { RandomModButton } from '@/components/search/RandomModButton';
import { SearchAutocomplete } from '@/components/search/SearchAutocomplete';
import { ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { GameSummary, PagedResponse, SearchModHit } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function HomePage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale: rawLocale } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  let games: GameSummary[] = [];
  let trendingMods: SearchModHit[] = [];
  let loadError: string | null = null;

  try {
    const [gamesRes, modsRes] = await Promise.all([
      serverApiFetch<PagedResponse<GameSummary>>(`${API_ROUTES.games}?pageSize=6`, locale),
      serverApiFetch<PagedResponse<SearchModHit>>(`${API_ROUTES.searchMods}?sortBy=trending&pageSize=6`, locale),
    ]);
    games = gamesRes.items;
    trendingMods = modsRes.items;
  } catch (error) {
    loadError = error instanceof Error ? error.message : dict.common.errorTitle;
  }

  return (
    <div className="d-flex flex-column gap-5">
      <section className="mf-hero p-4 p-md-5">
        <div className="row align-items-center g-4">
          <div className="col-12 col-lg-8">
            <span className="badge mf-badge-clean mb-3">
              <i className="bi bi-shield-check me-1" aria-hidden="true" />
              SHA-256 &amp; Virus Scan • nxm:// Ready
            </span>
            <h1 className="display-5 fw-bold mb-3">{dict.home.heroTitle}</h1>
            <p className="lead mf-muted mb-4">{dict.home.heroSubtitle}</p>
            <form action={`/${locale}/search`} method="get" className="d-flex flex-column flex-sm-row gap-2">
              <SearchAutocomplete
                id="heroSearch"
                name="q"
                locale={locale}
                inputClassName="form-control form-control-lg"
                placeholder={dict.home.searchPlaceholder}
              />
              <button type="submit" className="btn btn-lg mf-btn-accent px-4 flex-shrink-0">
                <i className="bi bi-search me-2" aria-hidden="true" />
                {dict.home.searchBtn}
              </button>
              <RandomModButton
                locale={locale}
                className="btn btn-lg btn-outline-info px-3 flex-shrink-0"
              />
            </form>
          </div>
          <div className="col-12 col-lg-4 d-none d-lg-flex flex-column gap-3">
            <div className="mf-elevated p-3 d-flex align-items-center gap-3">
              <i className="bi bi-boxes fs-2 text-warning" aria-hidden="true" />
              <div>
                <div className="fw-bold">{games.length}+ Oyun Kataloğu</div>
                <div className="small mf-muted">Dinamik kategori, sürüm &amp; etiket</div>
              </div>
            </div>
            <div className="mf-elevated p-3 d-flex align-items-center gap-3">
              <i className="bi bi-collection fs-2 text-info" aria-hidden="true" />
              <div>
                <div className="fw-bold">Sürümü Sabit Koleksiyonlar</div>
                <div className="small mf-muted">Tek tıkla paylaşılabilir mod paketleri</div>
              </div>
            </div>
            <div className="mf-elevated p-3 d-flex align-items-center gap-3">
              <i className="bi bi-lightning-charge fs-2 text-success" aria-hidden="true" />
              <div>
                <div className="fw-bold">Mod Yöneticisi API</div>
                <div className="small mf-muted">API Key &amp; imzalı nxm:// bağlantıları</div>
              </div>
            </div>
          </div>
        </div>
      </section>

      {loadError && (
        <ErrorAlert
          title={dict.common.errorTitle}
          message={`${loadError} (Backend API: http://localhost:5080)`}
        />
      )}

      <RecentlyViewedShelf locale={locale} />

      <section>
        <div className="d-flex justify-content-between align-items-center mb-3">
          <h2 className="h4 mb-0">{dict.home.featuredGames}</h2>
          <Link href={`/${locale}/games`} className="btn btn-outline-secondary btn-sm">
            {dict.home.viewAll}
          </Link>
        </div>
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
                      <h3 className="h5 text-white mb-0">{game.name}</h3>
                    </div>
                  </div>
                  <div className="p-3">
                    <p className="small mf-muted mb-2">{game.description}</p>
                    <div className="d-flex gap-3 small mf-muted">
                      <span><i className="bi bi-tags me-1" aria-hidden="true" />{game.categoryCount} kategori</span>
                      <span><i className="bi bi-git me-1" aria-hidden="true" />{game.versionCount} sürüm</span>
                    </div>
                  </div>
                </article>
              </Link>
            </div>
          ))}
        </div>
      </section>

      <section>
        <div className="d-flex justify-content-between align-items-center mb-3">
          <h2 className="h4 mb-0">{dict.home.trendingMods}</h2>
          <Link href={`/${locale}/search`} className="btn btn-outline-secondary btn-sm">
            {dict.home.viewAll}
          </Link>
        </div>
        <div className="row g-3">
          {trendingMods.map((mod) => (
            <div key={mod.id} className="col-12 col-md-6 col-xl-4">
              <ModCard mod={mod} locale={locale} dict={dict} />
            </div>
          ))}
        </div>
      </section>
    </div>
  );
}
