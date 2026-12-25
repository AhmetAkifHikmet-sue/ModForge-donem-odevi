import { redirect } from 'next/navigation';
import { ErrorAlert } from '@/components/ui/StateViews';
import { serverApiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ModDetail } from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';

export default async function ModByIdRedirectPage({
  params,
}: {
  params: Promise<{ locale: string; modId: string }>;
}) {
  const { locale: rawLocale, modId } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);

  let targetPath: string | null = null;
  let errorMessage: string | null = null;

  try {
    const mod = await serverApiFetch<ModDetail>(
      `${API_ROUTES.mods}/${encodeURIComponent(modId)}`,
      locale
    );
    if (mod?.gameSlug && mod?.slug) {
      targetPath = `/${locale}/games/${encodeURIComponent(mod.gameSlug)}/mods/${encodeURIComponent(mod.slug)}`;
    } else {
      errorMessage = locale === 'en' ? 'Mod not found.' : 'Mod bulunamadı.';
    }
  } catch (error) {
    errorMessage =
      error instanceof Error
        ? error.message
        : locale === 'en'
          ? 'Mod not found.'
          : 'Mod bulunamadı.';
  }

  if (targetPath) {
    redirect(targetPath);
  }

  return (
    <ErrorAlert
      title={dict.common.errorTitle}
      message={errorMessage ?? (locale === 'en' ? 'Mod not found.' : 'Mod bulunamadı.')}
    />
  );
}
