import { ModDetailClient } from '@/components/mods/ModDetailClient';
import { ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { BugReport, ModComment, ModDetail, RatingBreakdownDto } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function ModDetailPage({
  params,
}: {
  params: Promise<{ locale: string; slug: string; modSlug: string }>;
}) {
  const { locale: rawLocale, slug, modSlug } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  try {
    const mod = await serverApiFetch<ModDetail>(`${API_ROUTES.games}/${slug}/mods/${modSlug}`, locale);
    const [commentsRes, bugsRes, breakdownRes] = await Promise.allSettled([
      serverApiFetch<ModComment[]>(`${API_ROUTES.mods}/${mod.id}/comments`, locale),
      serverApiFetch<BugReport[]>(`${API_ROUTES.mods}/${mod.id}/bugs`, locale),
      serverApiFetch<RatingBreakdownDto>(`${API_ROUTES.mods}/${mod.id}/rating-breakdown`, locale),
    ]);

    const comments = commentsRes.status === 'fulfilled' && Array.isArray(commentsRes.value) ? commentsRes.value : [];
    const bugs = bugsRes.status === 'fulfilled' && Array.isArray(bugsRes.value) ? bugsRes.value : [];
    const initialRatingBreakdown = breakdownRes.status === 'fulfilled' ? breakdownRes.value : null;

    return (
      <ModDetailClient
        mod={mod}
        initialComments={comments}
        initialBugs={bugs}
        initialRatingBreakdown={initialRatingBreakdown}
        locale={locale}
        dict={dict}
      />
    );
  } catch (error) {
    return (
      <ErrorAlert
        title={dict.common.errorTitle}
        message={error instanceof Error ? error.message : 'Mod bulunamadı.'}
      />
    );
  }
}
