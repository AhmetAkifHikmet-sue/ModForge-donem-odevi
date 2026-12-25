'use client';

import Link from 'next/link';
import { useMemo, useState } from 'react';
import { ArchivePreviewModal } from '@/components/mods/ArchivePreviewModal';
import { useAppAuth } from '@/components/providers/AppProviders';
import { SafeMarkdown } from '@/components/ui/SafeMarkdown';
import { EmptyState } from '@/components/ui/StateViews';
import { apiFetch, formatBytes, formatCompactNumber } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES } from '@/lib/api/constants';
import type { ModDetail, ModFile } from '@/lib/api/contracts';
import { buildSha256VerifyCommand, getInstallGuide } from '@/lib/installGuides';
import type { Dictionary, Locale } from '@/lib/i18n/dictionaries';
import { buildVersionDiffFields } from '@/lib/playerHelpers';

interface ModVersionsClientProps {
  mod: ModDetail;
  locale: Locale;
  dict: Dictionary;
}

export function ModVersionsClient({ mod, locale, dict }: ModVersionsClientProps) {
  const { user, showToast } = useAppAuth();
  const isEn = locale === 'en';

  const patchFilters = useMemo(() => {
    const unique = new Set<string>(mod.compatibleGameVersions);
    return Array.from(unique);
  }, [mod.compatibleGameVersions]);

  const [selectedPatch, setSelectedPatch] = useState<string>('ALL');
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const [busyFileId, setBusyFileId] = useState<string | null>(null);
  const [nxmLink, setNxmLink] = useState<string | null>(null);

  const sortedFiles = useMemo(
    () =>
      [...mod.files].sort(
        (a, b) => new Date(b.createdAtUtc).getTime() - new Date(a.createdAtUtc).getTime()
      ),
    [mod.files]
  );

  const [previewFile, setPreviewFile] = useState<ModFile | null>(null);
  const [compareAId, setCompareAId] = useState<string>(() => sortedFiles[0]?.id ?? '');
  const [compareBId, setCompareBId] = useState<string>(() => sortedFiles[1]?.id ?? sortedFiles[0]?.id ?? '');

  const compareFileA = useMemo(
    () => sortedFiles.find((f) => f.id === compareAId) ?? sortedFiles[0] ?? null,
    [sortedFiles, compareAId]
  );

  const compareFileB = useMemo(
    () => sortedFiles.find((f) => f.id === compareBId) ?? sortedFiles[1] ?? sortedFiles[0] ?? null,
    [sortedFiles, compareBId]
  );

  const diffFields = useMemo(() => {
    if (!compareFileA || !compareFileB) return [];
    return buildVersionDiffFields(compareFileA, compareFileB, locale);
  }, [compareFileA, compareFileB, locale]);

  const diffCount = useMemo(
    () => diffFields.filter((field) => field.isDifferent).length,
    [diffFields]
  );

  const filteredFiles = useMemo(() => {
    if (selectedPatch === 'ALL') return sortedFiles;
    const token = selectedPatch.toLowerCase();
    const matches = sortedFiles.filter(
      (file) =>
        (file.description ?? '').toLowerCase().includes(token) ||
        (file.changelog ?? '').toLowerCase().includes(token) ||
        file.version.toLowerCase().includes(token)
    );
    return matches.length > 0 ? matches : sortedFiles;
  }, [selectedPatch, sortedFiles]);

  const guide = getInstallGuide(mod.gameSlug);
  const latestFile = sortedFiles.find((f) => f.isPrimary) ?? sortedFiles[0];
  const psCommand = buildSha256VerifyCommand(latestFile?.fileName ?? `${mod.slug}.zip`);

  const copyToClipboard = async (value: string, key: string) => {
    try {
      await navigator.clipboard.writeText(value);
      setCopiedId(key);
      showToast(dict.common.copied, 'info');
      window.setTimeout(() => setCopiedId(null), 2000);
    } catch {
      showToast(isEn ? 'Clipboard unavailable.' : 'Panoya kopyalanamadı.', 'warning');
    }
  };

  const handleManualDownload = async (fileId: string) => {
    setBusyFileId(fileId);
    try {
      const link = await apiFetch<{ downloadUrl: string; fileName: string }>(
        `${API_ROUTES.files}/${fileId}/download-link`,
        { method: 'POST', locale }
      );
      const target = link.downloadUrl.startsWith('http') ? link.downloadUrl : `${API_BASE_URL}${link.downloadUrl}`;
      window.open(target, '_blank', 'noopener,noreferrer');
      showToast(`${link.fileName} — X-Content-SHA256 header active.`);
    } catch (err) {
      showToast(err instanceof Error ? err.message : dict.common.errorTitle, 'danger');
    } finally {
      setBusyFileId(null);
    }
  };

  const handleNxmDownload = async (fileId: string) => {
    if (!user) {
      showToast(isEn ? 'Sign in to generate nxm:// links.' : 'nxm:// için giriş yapmalısınız.', 'warning');
      return;
    }
    setBusyFileId(fileId);
    try {
      const res = await apiFetch<{ nxmUri: string }>(`${API_ROUTES.manager}/files/${fileId}/nxm-link`, {
        method: 'POST',
        locale,
      });
      setNxmLink(res.nxmUri);
      showToast(isEn ? 'nxm:// deep link ready.' : 'nxm:// bağlantısı hazır.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : dict.common.errorTitle, 'danger');
    } finally {
      setBusyFileId(null);
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-start gap-3">
        <div>
          <Link href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}`} className="small text-decoration-none d-inline-block mb-1">
            <i className="bi bi-arrow-left me-1" aria-hidden="true" />
            {mod.title}
          </Link>
          <h1 className="h3 mb-1">{dict.mod.versionHistory}</h1>
          <p className="small mf-muted mb-0">
            {mod.gameName} • {sortedFiles.length} {isEn ? 'release archives' : 'sürüm arşivi'}
          </p>
        </div>
        <span className="badge mf-badge-clean align-self-center">
          <i className="bi bi-shield-check me-1" aria-hidden="true" />
          X-Content-SHA256
        </span>
      </div>

      <section className="mf-surface p-3 d-flex flex-column gap-2">
        <div className="small fw-semibold">
          <i className="bi bi-funnel me-1 text-warning" aria-hidden="true" />
          {isEn ? 'Filter by Game Patch' : 'Oyun Yamasına Göre Filtrele'}
        </div>
        <div className="d-flex flex-wrap gap-2">
          <button
            type="button"
            className={`btn btn-sm ${selectedPatch === 'ALL' ? 'mf-btn-accent' : 'btn-outline-secondary'}`}
            onClick={() => setSelectedPatch('ALL')}
          >
            {isEn ? 'All Patches' : 'Tüm Yamalar'} ({sortedFiles.length})
          </button>
          {patchFilters.map((patch) => (
            <button
              key={patch}
              type="button"
              className={`btn btn-sm ${selectedPatch === patch ? 'mf-btn-accent' : 'btn-outline-secondary'}`}
              onClick={() => setSelectedPatch(patch)}
            >
              {patch}
            </button>
          ))}
        </div>
      </section>

      {sortedFiles.length >= 2 && compareFileA && compareFileB && (
        <section className="mf-surface p-4 d-flex flex-column gap-3">
          <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
            <div>
              <h2 className="h5 mb-0 d-flex align-items-center gap-2">
                <i className="bi bi-layout-split text-warning" aria-hidden="true" />
                <span>{isEn ? 'Compare Versions' : 'Sürümleri Karşılaştır'}</span>
              </h2>
              <p className="small mf-muted mb-0 mt-1">
                {isEn
                  ? 'Select two releases to compare checksums, sizes, scan status and changelog differences.'
                  : 'İki sürüm seçerek boyut, SHA-256 özeti, tarama durumu ve değişiklik notu farklarını görün.'}
              </p>
            </div>
            <span className={`badge ${diffCount > 0 ? 'mf-badge-accent' : 'mf-badge-clean'}`}>
              {diffCount > 0
                ? isEn
                  ? `${diffCount} difference(s)`
                  : `${diffCount} fark bulundu`
                : isEn
                  ? 'Identical metadata'
                  : 'Özdeş sürümler'}
            </span>
          </div>

          <div className="row g-2 align-items-end">
            <div className="col-12 col-md-5">
              <label htmlFor="compareVersionA" className="form-label small mf-muted mb-1">
                {isEn ? 'Version A' : 'Sürüm A'}
              </label>
              <select
                id="compareVersionA"
                className="form-select form-select-sm"
                value={compareFileA.id}
                onChange={(e) => setCompareAId(e.target.value)}
              >
                {sortedFiles.map((file) => (
                  <option key={file.id} value={file.id}>
                    v{file.version} — {file.displayName}
                  </option>
                ))}
              </select>
            </div>
            <div className="col-12 col-md-2 d-flex justify-content-center">
              <button
                type="button"
                className="btn btn-outline-secondary btn-sm w-100"
                aria-label={isEn ? 'Swap Version A and Version B' : 'Sürüm A ve Sürüm B yer değiştir'}
                onClick={() => {
                  const prevA = compareFileA.id;
                  const prevB = compareFileB.id;
                  setCompareAId(prevB);
                  setCompareBId(prevA);
                }}
              >
                <i className="bi bi-arrow-left-right" aria-hidden="true" />
              </button>
            </div>
            <div className="col-12 col-md-5">
              <label htmlFor="compareVersionB" className="form-label small mf-muted mb-1">
                {isEn ? 'Version B' : 'Sürüm B'}
              </label>
              <select
                id="compareVersionB"
                className="form-select form-select-sm"
                value={compareFileB.id}
                onChange={(e) => setCompareBId(e.target.value)}
              >
                {sortedFiles.map((file) => (
                  <option key={file.id} value={file.id}>
                    v{file.version} — {file.displayName}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="table-responsive">
            <table className="table table-sm align-middle mb-0 small">
              <thead>
                <tr>
                  <th scope="col" style={{ width: '20%' }}>
                    {isEn ? 'Field' : 'Alan'}
                  </th>
                  <th scope="col" style={{ width: '40%' }}>
                    {isEn ? 'Version A' : 'Sürüm A'} (v{compareFileA.version})
                  </th>
                  <th scope="col" style={{ width: '40%' }}>
                    {isEn ? 'Version B' : 'Sürüm B'} (v{compareFileB.version})
                  </th>
                </tr>
              </thead>
              <tbody>
                {diffFields.map((field) => (
                  <tr
                    key={field.key}
                    className={field.isDifferent ? 'mf-diff-row' : undefined}
                    data-diff={field.isDifferent ? 'true' : 'false'}
                  >
                    <th scope="row" className="text-nowrap">
                      <span className="me-2">{field.label}</span>
                      {field.isDifferent && (
                        <span className="badge mf-badge-accent">{isEn ? 'Diff' : 'Farklı'}</span>
                      )}
                    </th>
                    <td className={field.key === 'changelog' ? 'mf-prewrap' : 'text-break'}>
                      {field.key === 'sha256Hex' ? (
                        <code title={field.valueA}>{field.valueA.slice(0, 20)}…</code>
                      ) : (
                        field.valueA
                      )}
                    </td>
                    <td className={field.key === 'changelog' ? 'mf-prewrap' : 'text-break'}>
                      {field.key === 'sha256Hex' ? (
                        <code title={field.valueB}>{field.valueB.slice(0, 20)}…</code>
                      ) : (
                        field.valueB
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {nxmLink && (
        <div className="alert alert-info mb-0 small d-flex flex-column gap-1">
          <strong>nxm:// Deep Link:</strong>
          <code className="text-break">{nxmLink}</code>
        </div>
      )}

      {filteredFiles.length === 0 ? (
        <EmptyState
          title={dict.common.emptyTitle}
          hint={isEn ? 'No uploaded files match this filter.' : 'Bu filtreye uygun sürüm dosyası yok.'}
          icon="bi-clock-history"
        />
      ) : (
        <div className="mf-timeline-rail d-flex flex-column gap-3 ms-2">
          {filteredFiles.map((file) => (
            <article key={file.id} className="position-relative mf-surface p-3 p-md-4 d-flex flex-column gap-3">
              <span className="mf-timeline-dot" aria-hidden="true" />
              <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
                <div className="min-w-0">
                  <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                    <h2 className="h5 mb-0 text-break">{file.displayName}</h2>
                    <span className="badge mf-badge-accent">v{file.version}</span>
                    {file.isPrimary && <span className="badge text-bg-primary">{isEn ? 'Latest / Primary' : 'Ana Sürüm'}</span>}
                    <span className={`badge ${file.scanStatus === 3 ? 'mf-badge-clean' : file.scanStatus === 4 ? 'text-bg-danger' : 'text-bg-secondary'}`}>
                      {file.scanStatus === 3 ? dict.common.cleanScan : file.scanStatus === 4 ? dict.common.infectedScan : file.scanStatus === 5 ? (isEn ? 'Failed' : 'Başarısız') : dict.common.pendingScan}
                    </span>
                  </div>
                  <div className="small mf-muted text-break">
                    {file.fileName} • {formatBytes(file.fileSizeBytes)} • {formatCompactNumber(file.downloadCount)} {dict.common.downloads.toLowerCase()} •{' '}
                    {new Date(file.createdAtUtc).toLocaleDateString(isEn ? 'en-US' : 'tr-TR')}
                  </div>
                </div>
                <div className="d-flex flex-wrap gap-2">
                  <button
                    type="button"
                    className="btn btn-outline-info btn-sm"
                    onClick={() => setPreviewFile(file)}
                  >
                    <i className="bi bi-folder2-open me-1" aria-hidden="true" />
                    {isEn ? 'Preview Contents' : 'İçeriği Önizle'}
                  </button>
                  <button
                    type="button"
                    className="btn mf-btn-accent btn-sm"
                    disabled={busyFileId === file.id}
                    onClick={() => void handleNxmDownload(file.id)}
                  >
                    <i className="bi bi-lightning-charge me-1" aria-hidden="true" />
                    nxm://
                  </button>
                  <button
                    type="button"
                    className="btn btn-outline-light btn-sm"
                    disabled={busyFileId === file.id}
                    onClick={() => void handleManualDownload(file.id)}
                  >
                    <i className="bi bi-download me-1" aria-hidden="true" />
                    {dict.mod.manualDownload}
                  </button>
                </div>
              </div>

              {(file.changelog || file.description) && (
                <div className="mf-elevated p-3 small">
                  <div className="fw-semibold mb-1">{isEn ? 'Changelog' : 'Değişiklik Notları'}</div>
                  <SafeMarkdown content={file.changelog ?? file.description ?? ''} className="mf-muted" />
                </div>
              )}

              <div className="mf-elevated p-3 small d-flex flex-column gap-2">
                <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                  <span className="fw-semibold">SHA-256:</span>
                  <button
                    type="button"
                    className="btn btn-outline-secondary btn-sm py-0"
                    onClick={() => void copyToClipboard(file.sha256Hex, `sha-${file.id}`)}
                  >
                    <i className={`bi ${copiedId === `sha-${file.id}` ? 'bi-check2' : 'bi-clipboard'} me-1`} aria-hidden="true" />
                    {copiedId === `sha-${file.id}` ? dict.common.copied : dict.common.copy}
                  </button>
                </div>
                <code className="text-break">{file.sha256Hex}</code>
              </div>
            </article>
          ))}
        </div>
      )}

      <section className="mf-surface p-4 d-flex flex-column gap-2">
        <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
          <h2 className="h5 mb-0">
            <i className="bi bi-terminal text-info me-2" aria-hidden="true" />
            {dict.mod.verifySha256}
          </h2>
          <button
            type="button"
            className="btn btn-outline-secondary btn-sm"
            onClick={() => void copyToClipboard(psCommand, 'ps-main')}
          >
            <i className={`bi ${copiedId === 'ps-main' ? 'bi-check2' : 'bi-clipboard'} me-1`} aria-hidden="true" />
            {copiedId === 'ps-main' ? dict.common.copied : dict.common.copy}
          </button>
        </div>
        <p className="small mf-muted mb-1">
          {isEn
            ? `After downloading, compare the PowerShell output against the SHA-256 digest above. Target folder for ${guide.gameName}: `
            : `İndirme tamamlandıktan sonra PowerShell çıktısını yukarıdaki SHA-256 özetiyle karşılaştırın. ${guide.gameName} hedef klasörü: `}
          <code>{guide.targetFolder}</code>
        </p>
        <div className="p-3 rounded" style={{ backgroundColor: 'var(--mf-bg-canvas)', border: '1px solid var(--mf-border)' }}>
          <code className="text-break small">{psCommand}</code>
        </div>
      </section>

      {previewFile && (
        <ArchivePreviewModal
          fileId={previewFile.id}
          fileName={previewFile.fileName}
          displayName={previewFile.displayName}
          locale={locale}
          onClose={() => setPreviewFile(null)}
        />
      )}
    </div>
  );
}
