import { ModCard } from '@/components/mods/ModCard';
import { RecentlyViewedShelf } from '@/components/mods/RecentlyViewedShelf';
import { RandomModButton } from '@/components/search/RandomModButton';
import { SearchAutocomplete } from '@/components/search/SearchAutocomplete';
import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { GameSummary, PagedResponse, SearchModHit } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function SearchPage({
  params,
  searchParams,
}: {
  params: Promise<{ locale: string }>;
  searchParams: Promise<{
    q?: string;
    gameSlug?: string;
    sortBy?: string;
    isPaid?: string;
    includeAdult?: string;
    tag?: string;
  }>;
}) {
  const { locale: rawLocale } = await params;
  const sp = await searchParams;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);
  const isEn = locale === 'en';

  let games: GameSummary[] = [];
  let hits: SearchModHit[] = [];
  let loadError: string | null = null;

  try {
    const query = new URLSearchParams();
    if (sp.q) query.set('q', sp.q);
    if (sp.gameSlug) query.set('gameSlug', sp.gameSlug);
    if (sp.tag) query.set('tag', sp.tag);
    if (sp.isPaid === 'true' || sp.isPaid === 'false') {
      query.set('isPaid', sp.isPaid);
    }
    query.set('sortBy', sp.sortBy ?? 'trending');
    query.set('includeAdult', sp.includeAdult === 'true' ? 'true' : 'false');

    const [gamesRes, searchRes] = await Promise.all([
      serverApiFetch<PagedResponse<GameSummary>>(`${API_ROUTES.games}?pageSize=50`, locale),
      serverApiFetch<PagedResponse<SearchModHit>>(`${API_ROUTES.searchMods}?${query.toString()}`, locale),
    ]);
    games = gamesRes.items;
    hits = searchRes.items;
  } catch (error) {
    loadError = error instanceof Error ? error.message : dict.common.errorTitle;
  }

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <h1 className="h3 mb-0">{dict.nav.search}</h1>
        <RandomModButton
          locale={locale}
          gameSlug={sp.gameSlug}
          includeAdult={sp.includeAdult === 'true'}
          className="btn btn-outline-info btn-sm"
        />
      </div>

      <form method="get" className="mf-surface p-3">
        <div className="row g-2 align-items-end">
          <div className="col-12 col-lg-3">
            <SearchAutocomplete
              id="searchQ"
              name="q"
              locale={locale}
              defaultValue={sp.q ?? ''}
              label={isEn ? 'Search' : 'Arama'}
              placeholder={dict.home.searchPlaceholder}
              inputClassName="form-control"
            />
          </div>
          <div className="col-6 col-md-4 col-lg-2">
            <label htmlFor="searchGame" className="form-label small mf-muted mb-1">
              {isEn ? 'Game' : 'Oyun'}
            </label>
            <select id="searchGame" name="gameSlug" defaultValue={sp.gameSlug ?? ''} className="form-select">
              <option value="">{isEn ? 'All' : 'Tümü'}</option>
              {games.map((g) => (
                <option key={g.id} value={g.slug}>{g.name}</option>
              ))}
            </select>
          </div>
          <div className="col-6 col-md-4 col-lg-2">
            <label htmlFor="searchPrice" className="form-label small mf-muted mb-1">
              {isEn ? 'Price' : 'Fiyat'}
            </label>
            <select id="searchPrice" name="isPaid" defaultValue={sp.isPaid ?? ''} className="form-select">
              <option value="">{isEn ? 'All' : 'Tümü'}</option>
              <option value="false">{dict.common.free}</option>
              <option value="true">{dict.common.paid}</option>
            </select>
          </div>
          <div className="col-6 col-md-4 col-lg-2">
            <label htmlFor="searchSort" className="form-label small mf-muted mb-1">
              {isEn ? 'Sort By' : 'Sıralama'}
            </label>
            <select id="searchSort" name="sortBy" defaultValue={sp.sortBy ?? 'trending'} className="form-select">
              <option value="trending">{isEn ? 'Trending' : 'Trend'}</option>
              <option value="popular">{isEn ? 'Most Downloaded' : 'En Çok İndirilen'}</option>
              <option value="endorsed">{isEn ? 'Most Endorsed' : 'En Çok Onaylanan'}</option>
              <option value="newest">{isEn ? 'Newest' : 'En Yeni'}</option>
              <option value="rating">{isEn ? 'Highest Rated' : 'En Yüksek Puan'}</option>
              <option value="price_asc">{isEn ? 'Price: Low to High' : 'Fiyat: Artan'}</option>
              <option value="price_desc">{isEn ? 'Price: High to Low' : 'Fiyat: Azalan'}</option>
            </select>
          </div>
          <div className="col-3 col-lg-1">
            <div className="form-check mb-2">
              <input
                id="searchAdult"
                name="includeAdult"
                value="true"
                type="checkbox"
                defaultChecked={sp.includeAdult === 'true'}
                className="form-check-input"
              />
              <label htmlFor="searchAdult" className="form-check-label small">18+</label>
            </div>
          </div>
          <div className="col-9 col-lg-2">
            <button type="submit" className="btn mf-btn-accent w-100">
              <i className="bi bi-funnel me-1" aria-hidden="true" />
              {isEn ? 'Filter' : 'Filtrele'}
            </button>
          </div>
        </div>
      </form>

      {loadError && <ErrorAlert title={dict.common.errorTitle} message={loadError} />}

      <RecentlyViewedShelf locale={locale} />

      {hits.length === 0 && !loadError ? (
        <EmptyState title={dict.common.emptyTitle} hint={dict.common.emptyHint} icon="bi-search" />
      ) : (
        <div className="row g-3">
          {hits.map((mod) => (
            <div key={mod.id} className="col-12 col-md-6 col-xl-4">
              <ModCard mod={mod} locale={locale} dict={dict} />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
