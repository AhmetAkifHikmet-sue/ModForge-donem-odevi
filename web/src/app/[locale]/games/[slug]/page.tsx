import Link from 'next/link';
import { ModCard } from '@/components/mods/ModCard';
import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { GameDetail, ModSummary, PagedResponse } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function GameDetailPage({
  params,
  searchParams,
}: {
  params: Promise<{ locale: string; slug: string }>;
  searchParams: Promise<{ categoryId?: string; sortBy?: string; q?: string; version?: string }>;
}) {
  const { locale: rawLocale, slug } = await params;
  const sp = await searchParams;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  let game: GameDetail | null = null;
  let mods: ModSummary[] = [];
  let loadError: string | null = null;

  try {
    const query = new URLSearchParams();
    if (sp.categoryId) query.set('categoryId', sp.categoryId);
    if (sp.sortBy) query.set('sortBy', sp.sortBy);
    if (sp.q) query.set('q', sp.q);
    if (sp.version) query.set('gameVersion', sp.version);

    const [gameData, modsData] = await Promise.all([
      serverApiFetch<GameDetail>(`${API_ROUTES.games}/${slug}`, locale),
      serverApiFetch<PagedResponse<ModSummary>>(`${API_ROUTES.games}/${slug}/mods?${query.toString()}`, locale),
    ]);
    game = gameData;
    mods = modsData.items;
  } catch (error) {
    loadError = error instanceof Error ? error.message : dict.common.errorTitle;
  }

  if (loadError || !game) {
    return <ErrorAlert title={dict.common.errorTitle} message={loadError ?? 'Game not found'} />;
  }

  return (
    <div className="d-flex flex-column gap-4">
      <section className="mf-hero mf-hero-media p-4">
        {(game.bannerImageUrl ?? game.coverImageUrl) && (
          <>
            <img
              src={(game.bannerImageUrl ?? game.coverImageUrl)!}
              alt={game.name}
              className="mf-media-cover"
            />
            <div className="mf-hero-scrim" aria-hidden="true" />
          </>
        )}
        <div className="mf-media-foreground">
        <div className="d-flex flex-wrap justify-content-between align-items-start gap-3">
          <div>
            <span className="badge mf-badge-accent mb-2">{game.genre} • {game.releaseYear}</span>
            <h1 className="h2 fw-bold text-white mb-2">{game.name}</h1>
            <p className="text-light text-opacity-75 mb-0">{game.description}</p>
          </div>
          <Link href={`/${locale}/studio`} className="btn mf-btn-accent btn-sm">
            <i className="bi bi-cloud-upload me-1" aria-hidden="true" />
            Mod Yükle
          </Link>
        </div>

        <div className="d-flex flex-wrap gap-2 mt-3">
          <Link
            href={`/${locale}/games/${game.slug}`}
            className={`btn btn-sm ${!sp.categoryId ? 'mf-btn-accent' : 'btn-outline-light'}`}
          >
            Tümü
          </Link>
          {game.categories.map((cat) => (
            <Link
              key={cat.id}
              href={`/${locale}/games/${game.slug}?categoryId=${cat.id}`}
              className={`btn btn-sm ${sp.categoryId === cat.id ? 'mf-btn-accent' : 'btn-outline-light'}`}
            >
              {locale === 'en' ? cat.nameEn : cat.nameTr}
            </Link>
          ))}
        </div>
        </div>
      </section>

      <div className="d-flex flex-wrap gap-2 align-items-center small">
        <span className="mf-muted">{dict.mod.compatibleVersions}:</span>
        {game.versions.map((ver) => (
          <Link
            key={ver.id}
            href={`/${locale}/games/${game.slug}?version=${encodeURIComponent(ver.versionLabel)}`}
            className={`badge text-decoration-none ${sp.version === ver.versionLabel ? 'mf-badge-accent' : 'text-bg-secondary'}`}
          >
            {ver.versionLabel}
          </Link>
        ))}
      </div>

      {mods.length === 0 ? (
        <EmptyState title={dict.common.emptyTitle} hint={dict.common.emptyHint} icon="bi-box-seam" />
      ) : (
        <div className="row g-3">
          {mods.map((mod) => (
            <div key={mod.id} className="col-12 col-md-6 col-xl-4">
              <ModCard mod={mod} locale={locale} dict={dict} />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
