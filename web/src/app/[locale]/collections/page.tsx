import Link from 'next/link';
import { CreateCollectionButton } from '@/components/collections/CreateCollectionButton';
import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { ModCollection, PagedResponse } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function CollectionsPage({ params }: { params: Promise<{ locale: string }> }) {
  const { locale: rawLocale } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  let collections: ModCollection[] = [];
  let loadError: string | null = null;

  try {
    const res = await serverApiFetch<PagedResponse<ModCollection>>(API_ROUTES.collections, locale);
    collections = res.items;
  } catch (err) {
    loadError = err instanceof Error ? err.message : dict.common.errorTitle;
  }

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-3">
        <div>
          <h1 className="h3 mb-1">{dict.nav.collections}</h1>
          <p className="mf-muted mb-0">
            {locale === 'en'
              ? 'Version-pinned, curated mod packs ready to share and install.'
              : 'Sürümleri sabitlenmiş, tek seferde kurulabilir kürasyonlu mod paketleri.'}
          </p>
        </div>
        <CreateCollectionButton locale={locale} />
      </div>

      {loadError && <ErrorAlert title={dict.common.errorTitle} message={loadError} />}

      {collections.length === 0 && !loadError ? (
        <EmptyState title={dict.common.emptyTitle} hint={dict.common.emptyHint} icon="bi-collection" />
      ) : (
        <div className="row g-3">
          {collections.map((col) => {
            const latestRev = col.revisions?.[0];
            return (
              <div key={col.id} className="col-12 col-md-6">
                <Link href={`/${locale}/collections/${col.slug}`} className="text-decoration-none">
                  <article className="mf-surface mf-card-hover p-4 h-100 d-flex flex-column gap-2">
                    <div className="d-flex justify-content-between align-items-start gap-2">
                      <span className="badge mf-badge-accent">{col.gameSlug}</span>
                      <span className="badge text-bg-secondary">Rev {col.latestRevisionNumber}</span>
                    </div>
                    <h2 className="h5 text-body mb-0">{col.title}</h2>
                    <p className="small mf-muted flex-grow-1 mb-0">{col.summary}</p>
                    <div className="small mf-muted pt-2 border-top d-flex justify-content-between" style={{ borderColor: 'var(--mf-border)' }}>
                      <span>Küratör: {col.curatorNameSnapshot}</span>
                      <span>{latestRev?.items?.length ?? 0} mod • {col.downloadCount} indirme</span>
                    </div>
                  </article>
                </Link>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
