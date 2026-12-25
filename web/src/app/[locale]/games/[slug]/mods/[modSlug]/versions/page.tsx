import { ModVersionsClient } from '@/components/mods/ModVersionsClient';
import { ErrorAlert } from '@/components/ui/StateViews';
import { API_ROUTES } from '@/lib/api/constants';
import { serverApiFetch } from '@/lib/api/apiClient';
import type { ModDetail } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function ModVersionsPage({
  params,
}: {
  params: Promise<{ locale: string; slug: string; modSlug: string }>;
}) {
  const { locale: rawLocale, slug, modSlug } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  try {
    const mod = await serverApiFetch<ModDetail>(`${API_ROUTES.games}/${slug}/mods/${modSlug}`, locale);
    return <ModVersionsClient mod={mod} locale={locale} dict={dict} />;
  } catch (error) {
    return (
      <ErrorAlert
        title={dict.common.errorTitle}
        message={error instanceof Error ? error.message : 'Sürüm geçmişi yüklenemedi.'}
      />
    );
  }
}
