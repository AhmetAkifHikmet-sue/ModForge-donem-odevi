'use client';

import { useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { getStoredAccessToken } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES } from '@/lib/api/constants';
import type { ProblemDetails } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface CollectionExportButtonsProps {
  slug: string;
  locale: Locale;
}

export function CollectionExportButtons({ slug, locale }: CollectionExportButtonsProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [downloadingFormat, setDownloadingFormat] = useState<'txt' | 'json' | null>(null);

  const handleDownload = async (format: 'txt' | 'json') => {
    setDownloadingFormat(format);
    try {
      const token = getStoredAccessToken();
      const url = `${API_BASE_URL}${API_ROUTES.collections}/${encodeURIComponent(slug)}/manifest?format=${format}`;
      const response = await fetch(url, {
        headers: {
          'Accept-Language': locale,
          ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        cache: 'no-store',
      });

      if (!response.ok) {
        const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
        throw new Error(
          problem?.detail ??
            problem?.title ??
            (isEn ? `Export failed (${response.status}).` : `Dışa aktarma başarısız (${response.status}).`)
        );
      }

      const blob = await response.blob();
      const objectUrl = URL.createObjectURL(blob);
      const fileName = format === 'json' ? 'modforge-manifest.json' : 'load-order.txt';
      const anchor = document.createElement('a');
      anchor.href = objectUrl;
      anchor.download = fileName;
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);

      showToast(
        isEn ? `${fileName} downloaded.` : `${fileName} indirildi.`,
        'success'
      );
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not export manifest.'
            : 'Manifest dışa aktarılamadı.',
        'danger'
      );
    } finally {
      setDownloadingFormat(null);
    }
  };

  return (
    <div className="d-flex flex-wrap gap-2">
      <button
        type="button"
        className="btn mf-btn-accent btn-sm"
        disabled={downloadingFormat !== null}
        onClick={() => void handleDownload('txt')}
      >
        {downloadingFormat === 'txt' ? (
          <span className="spinner-border spinner-border-sm me-1" aria-hidden="true" />
        ) : (
          <i className="bi bi-file-text me-1" aria-hidden="true" />
        )}
        load-order.txt
      </button>
      <button
        type="button"
        className="btn btn-outline-info btn-sm"
        disabled={downloadingFormat !== null}
        onClick={() => void handleDownload('json')}
      >
        {downloadingFormat === 'json' ? (
          <span className="spinner-border spinner-border-sm me-1" aria-hidden="true" />
        ) : (
          <i className="bi bi-filetype-json me-1" aria-hidden="true" />
        )}
        modforge-manifest.json
      </button>
    </div>
  );
}
