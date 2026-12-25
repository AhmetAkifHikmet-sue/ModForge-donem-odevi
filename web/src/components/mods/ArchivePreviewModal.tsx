'use client';

import { useEffect, useId, useMemo, useState } from 'react';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatBytes } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ArchiveEntryDto, ArchivePreviewResponse } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface ArchivePreviewModalProps {
  fileId: string;
  fileName: string;
  displayName?: string;
  locale: Locale;
  onClose: () => void;
}

interface NormalizedEntry extends ArchiveEntryDto {
  normalizedPath: string;
  depth: number;
  baseName: string;
}

function getEntryIconClass(entry: NormalizedEntry): string {
  if (entry.isDirectory) return 'bi-folder-fill text-warning';
  const lower = entry.baseName.toLowerCase();
  if (lower.endsWith('.esp') || lower.endsWith('.esm') || lower.endsWith('.esl')) {
    return 'bi-plug-fill text-info';
  }
  if (lower.endsWith('.dll') || lower.endsWith('.exe') || lower.endsWith('.asi')) {
    return 'bi-cpu text-danger';
  }
  if (
    lower.endsWith('.dds') ||
    lower.endsWith('.png') ||
    lower.endsWith('.jpg') ||
    lower.endsWith('.jpeg') ||
    lower.endsWith('.webp')
  ) {
    return 'bi-file-earmark-image text-success';
  }
  if (
    lower.endsWith('.txt') ||
    lower.endsWith('.md') ||
    lower.endsWith('.ini') ||
    lower.endsWith('.json') ||
    lower.endsWith('.xml') ||
    lower.endsWith('.cfg') ||
    lower.endsWith('.toml')
  ) {
    return 'bi-file-earmark-text text-info';
  }
  if (lower.endsWith('.zip') || lower.endsWith('.7z') || lower.endsWith('.rar')) {
    return 'bi-file-earmark-zip text-warning';
  }
  return 'bi-file-earmark mf-muted';
}

function normalizeEntries(entries: ArchiveEntryDto[]): NormalizedEntry[] {
  return entries
    .map((entry) => {
      const cleaned = entry.path.replace(/\\/g, '/').replace(/^\/+/, '').replace(/\/+$/, '');
      const segments = cleaned.split('/').filter(Boolean);
      const depth = Math.max(0, segments.length - 1);
      const baseName = segments[segments.length - 1] ?? entry.path;
      return {
        ...entry,
        normalizedPath: cleaned || entry.path,
        depth,
        baseName,
      };
    })
    .sort((a, b) => a.normalizedPath.localeCompare(b.normalizedPath));
}

export function ArchivePreviewModal({
  fileId,
  fileName,
  displayName,
  locale,
  onClose,
}: ArchivePreviewModalProps) {
  const isEn = locale === 'en';
  const titleId = useId();
  const filterId = useId();

  const [preview, setPreview] = useState<ArchivePreviewResponse | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [filterQuery, setFilterQuery] = useState('');
  const [retryCount, setRetryCount] = useState(0);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  useEffect(() => {
    const controller = new AbortController();
    let isActive = true;

    const loadPreview = async () => {
      setIsLoading(true);
      setErrorMessage(null);
      try {
        const data = await apiFetch<ArchivePreviewResponse>(
          `${API_ROUTES.files}/${encodeURIComponent(fileId)}/preview`,
          { locale, signal: controller.signal }
        );
        if (!isActive) return;
        setPreview(data ?? null);
      } catch (err) {
        if (err instanceof Error && err.name === 'AbortError') return;
        if (!isActive) return;
        setErrorMessage(
          err instanceof Error
            ? err.message
            : isEn
              ? 'Could not read archive contents.'
              : 'Arşiv içeriği okunamadı.'
        );
      } finally {
        if (isActive) setIsLoading(false);
      }
    };

    void loadPreview();

    return () => {
      isActive = false;
      controller.abort();
    };
  }, [fileId, locale, isEn, retryCount]);

  const normalizedEntries = useMemo(
    () => normalizeEntries(Array.isArray(preview?.entries) ? preview.entries : []),
    [preview]
  );

  const filteredEntries = useMemo(() => {
    const needle = filterQuery.trim().toLowerCase();
    if (!needle) return normalizedEntries;
    return normalizedEntries.filter((entry) =>
      entry.normalizedPath.toLowerCase().includes(needle)
    );
  }, [normalizedEntries, filterQuery]);

  const totals = useMemo(() => {
    let uncompressed = 0;
    let compressed = 0;
    let fileCount = 0;
    let dirCount = 0;
    for (const entry of normalizedEntries) {
      if (entry.isDirectory) {
        dirCount += 1;
      } else {
        fileCount += 1;
        uncompressed += Math.max(0, entry.sizeBytes);
        compressed += Math.max(0, entry.compressedSizeBytes);
      }
    }
    return { uncompressed, compressed, fileCount, dirCount };
  }, [normalizedEntries]);

  return (
    <>
      <div className="mf-overlay-backdrop" onClick={onClose} aria-hidden="true" />
      <div
        className="mf-modal-panel p-4"
        style={{ width: 'min(820px, calc(100vw - 1.5rem))' }}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
      >
        <div className="d-flex justify-content-between align-items-start gap-3 mb-3">
          <div className="min-w-0">
            <h2 id={titleId} className="h5 mb-1 d-flex align-items-center gap-2">
              <i className="bi bi-file-earmark-zip text-warning flex-shrink-0" aria-hidden="true" />
              <span className="text-truncate">{displayName ?? fileName}</span>
            </h2>
            <div className="small mf-muted text-break font-monospace">{preview?.fileName ?? fileName}</div>
          </div>
          <button
            type="button"
            className="btn-close flex-shrink-0"
            aria-label={isEn ? 'Close archive preview' : 'Arşiv önizlemesini kapat'}
            onClick={onClose}
          />
        </div>

        {isLoading ? (
          <LoadingSkeleton rows={5} variant="list" />
        ) : errorMessage ? (
          <ErrorAlert
            title={isEn ? 'Preview unavailable' : 'Önizleme alınamadı'}
            message={errorMessage}
            retryLabel={isEn ? 'Retry' : 'Tekrar Dene'}
            onRetry={() => setRetryCount((count) => count + 1)}
          />
        ) : !preview || normalizedEntries.length === 0 ? (
          <EmptyState
            title={isEn ? 'Archive is empty' : 'Arşiv boş görünüyor'}
            hint={
              isEn
                ? 'No central directory entries were found for this file.'
                : 'Bu dosya için arşiv dizin kaydı bulunamadı.'
            }
            icon="bi-folder2-open"
          />
        ) : (
          <div className="d-flex flex-column gap-3">
            <div className="d-flex flex-wrap align-items-center justify-content-between gap-2">
              <div className="d-flex flex-wrap gap-2 align-items-center small">
                <span className="badge mf-badge-accent text-uppercase">{preview.format || 'ZIP'}</span>
                <span className="badge text-bg-secondary">
                  {preview.totalEntries} {isEn ? 'entries' : 'kayıt'}
                </span>
                <span className="mf-muted">
                  {totals.fileCount} {isEn ? 'files' : 'dosya'}, {totals.dirCount}{' '}
                  {isEn ? 'folders' : 'klasör'}
                </span>
                {totals.uncompressed > 0 && (
                  <span className="mf-muted">
                    • {formatBytes(totals.uncompressed)}
                    {totals.compressed > 0 && (
                      <span>
                        {' '}
                        ({formatBytes(totals.compressed)} {isEn ? 'packed' : 'sıkışık'})
                      </span>
                    )}
                  </span>
                )}
              </div>
            </div>

            {preview.isTruncated && (
              <div className="alert alert-warning py-2 px-3 small mb-0 d-flex align-items-center gap-2" role="status">
                <i className="bi bi-exclamation-triangle-fill flex-shrink-0" aria-hidden="true" />
                <span>
                  {isEn
                    ? `Showing first ${normalizedEntries.length} of ${preview.totalEntries} archive entries.`
                    : `Toplam ${preview.totalEntries} kaydın ilk ${normalizedEntries.length} öğesi gösteriliyor.`}
                </span>
              </div>
            )}

            <div className="input-group input-group-sm">
              <span className="input-group-text">
                <i className="bi bi-search" aria-hidden="true" />
              </span>
              <label htmlFor={filterId} className="visually-hidden">
                {isEn ? 'Filter archive paths' : 'Arşiv dosyalarında filtrele'}
              </label>
              <input
                id={filterId}
                type="search"
                className="form-control"
                placeholder={isEn ? 'Filter by filename or folder...' : 'Dosya veya klasör adına göre filtrele...'}
                value={filterQuery}
                onChange={(event) => setFilterQuery(event.target.value)}
              />
              {filterQuery && (
                <button
                  type="button"
                  className="btn btn-outline-secondary"
                  onClick={() => setFilterQuery('')}
                  aria-label={isEn ? 'Clear filter' : 'Filtreyi temizle'}
                >
                  <i className="bi bi-x-lg" aria-hidden="true" />
                </button>
              )}
            </div>

            {filteredEntries.length === 0 ? (
              <div className="mf-elevated p-4 text-center small mf-muted">
                {isEn
                  ? `No files match "${filterQuery.trim()}".`
                  : `"${filterQuery.trim()}" aramasıyla eşleşen dosya bulunamadı.`}
              </div>
            ) : (
              <div
                className="mf-elevated rounded overflow-y-auto"
                style={{ maxHeight: 400 }}
                role="region"
                aria-label={isEn ? 'Archive directory tree' : 'Arşiv klasör ağacı'}
              >
                {filteredEntries.map((entry) => {
                  const indentPx = Math.min(entry.depth, 8) * 16;
                  return (
                    <div
                      key={`${entry.isDirectory ? 'd' : 'f'}:${entry.normalizedPath}`}
                      className="mf-tree-row px-3 py-2 d-flex justify-content-between align-items-center gap-2 small"
                    >
                      <div
                        className="d-flex align-items-center gap-2 min-w-0"
                        style={{ paddingLeft: `${indentPx}px` }}
                        title={entry.normalizedPath}
                      >
                        {entry.depth > 0 && (
                          <span className="mf-muted opacity-50 flex-shrink-0" aria-hidden="true">
                            └
                          </span>
                        )}
                        <i className={`bi ${getEntryIconClass(entry)} flex-shrink-0`} aria-hidden="true" />
                        <span className={`text-truncate ${entry.isDirectory ? 'fw-semibold' : 'font-monospace'}`}>
                          {entry.baseName}
                          {entry.isDirectory ? '/' : ''}
                        </span>
                      </div>
                      <div className="d-flex align-items-center gap-2 flex-shrink-0 text-nowrap mf-muted">
                        {entry.isDirectory ? (
                          <span className="badge text-bg-secondary">{isEn ? 'DIR' : 'KLASÖR'}</span>
                        ) : (
                          <>
                            <span>{formatBytes(entry.sizeBytes)}</span>
                            {entry.compressedSizeBytes > 0 && entry.compressedSizeBytes !== entry.sizeBytes && (
                              <span className="d-none d-sm-inline opacity-75">
                                ({formatBytes(entry.compressedSizeBytes)})
                              </span>
                            )}
                          </>
                        )}
                      </div>
                    </div>
                  );
                })}
              </div>
            )}

            <div className="d-flex justify-content-between align-items-center small mf-muted">
              <span>
                {filterQuery.trim()
                  ? isEn
                    ? `Filtered: ${filteredEntries.length} / ${normalizedEntries.length}`
                    : `Filtrelenen: ${filteredEntries.length} / ${normalizedEntries.length}`
                  : isEn
                    ? 'Read-only central directory inspection'
                    : 'Salt okunur arşiv dizin önizlemesi'}
              </span>
              <button type="button" className="btn btn-outline-secondary btn-sm" onClick={onClose}>
                {isEn ? 'Close' : 'Kapat'}
              </button>
            </div>
          </div>
        )}
      </div>
    </>
  );
}
