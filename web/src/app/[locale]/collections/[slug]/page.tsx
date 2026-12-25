import { CollectionExportButtons } from '@/components/collections/CollectionExportButtons';
import { CollectionLoadOrderViewer } from '@/components/collections/CollectionLoadOrderViewer';
import { ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { ModCollection } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function CollectionDetailPage({
  params,
}: {
  params: Promise<{ locale: string; slug: string }>;
}) {
  const { locale: rawLocale, slug } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  try {
    const col = await serverApiFetch<ModCollection>(`${API_ROUTES.collections}/${slug}`, locale);
    const rev = col.revisions[0];

    return (
      <div className="d-flex flex-column gap-4">
        <section className="mf-hero p-4 d-flex flex-column flex-md-row justify-content-between align-items-md-center gap-3">
          <div>
            <span className="badge mf-badge-accent mb-2">{col.gameSlug} • Rev {col.latestRevisionNumber}</span>
            <h1 className="h2 fw-bold mb-2">{col.title}</h1>
            <p className="mf-muted mb-2">{col.summary}</p>
            <div className="small mf-muted">
              {locale === 'en' ? 'Curator' : 'Küratör'}: {col.curatorNameSnapshot} •{' '}
              {locale === 'en' ? 'Game version' : 'Oyun sürümü'}: {rev?.gameVersion ?? '-'}
            </div>
          </div>
          <CollectionExportButtons slug={col.slug} locale={locale} />
        </section>

        <CollectionLoadOrderViewer
          collectionTitle={col.title}
          gameSlug={col.gameSlug}
          gameVersion={rev?.gameVersion ?? '-'}
          initialItems={rev?.items ?? []}
          locale={locale}
        />
      </div>
    );
  } catch (err) {
    return <ErrorAlert title={dict.common.errorTitle} message={err instanceof Error ? err.message : 'Koleksiyon bulunamadı.'} />;
  }
}
