'use client';

import { useRouter } from 'next/navigation';
import { useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { SearchModHit } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface RandomModButtonProps {
  locale: Locale;
  gameSlug?: string;
  includeAdult?: boolean;
  className?: string;
  label?: string;
  onBeforeNavigate?: () => void;
}

export function RandomModButton({
  locale,
  gameSlug,
  includeAdult = false,
  className = 'btn btn-outline-info',
  label,
  onBeforeNavigate,
}: RandomModButtonProps) {
  const router = useRouter();
  const { showToast } = useAppAuth();
  const [isLoading, setIsLoading] = useState(false);
  const isEn = locale === 'en';

  const handleDiscoverRandom = async () => {
    setIsLoading(true);
    try {
      const qs = new URLSearchParams();
      if (gameSlug?.trim()) qs.set('gameSlug', gameSlug.trim());
      qs.set('includeAdult', includeAdult ? 'true' : 'false');

      const hit = await apiFetch<SearchModHit>(`${API_ROUTES.searchRandom}?${qs.toString()}`, {
        locale,
        skipAuth: true,
      });

      if (!hit?.gameSlug || !hit?.slug) {
        showToast(
          isEn ? 'No matching mod found to explore.' : 'Keşfedilecek uygun mod bulunamadı.',
          'warning'
        );
        return;
      }

      onBeforeNavigate?.();
      router.push(`/${locale}/games/${hit.gameSlug}/mods/${hit.slug}`);
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not load a random mod right now.'
            : 'Rastgele mod şu anda getirilemedi.',
        'danger'
      );
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <button
      type="button"
      className={className}
      onClick={() => void handleDiscoverRandom()}
      disabled={isLoading}
    >
      {isLoading ? (
        <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />
      ) : (
        <i className="bi bi-dice-5 me-2" aria-hidden="true" />
      )}
      {label ?? (isEn ? 'Random Mod' : 'Rastgele Mod')}
    </button>
  );
}
