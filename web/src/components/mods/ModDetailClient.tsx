'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState } from 'react';
import { ArchivePreviewModal } from '@/components/mods/ArchivePreviewModal';
import { ModCommentsTab } from '@/components/mods/ModCommentsTab';
import { ModDependencyGraph } from '@/components/mods/ModDependencyGraph';
import { ModScreenshotsTab } from '@/components/mods/ModScreenshotsTab';
import { useAppAuth, useCart, useCheckout } from '@/components/providers/AppProviders';
import { SafeMarkdown } from '@/components/ui/SafeMarkdown';
import { apiFetch, formatBytes, formatCompactNumber, formatPrice } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES, STORAGE_KEYS } from '@/lib/api/constants';
import type {
  BugReport,
  CartItem,
  FollowModStatusResponse,
  ModComment,
  ModDetail,
  ModFile,
  RatingBreakdownDto,
} from '@/lib/api/contracts';
import { buildSha256VerifyCommand, getInstallGuide } from '@/lib/installGuides';
import type { Dictionary, Locale } from '@/lib/i18n/dictionaries';
import { isSafeHttpUrl, saveRecentlyViewedMod } from '@/lib/playerHelpers';

interface ModDetailClientProps {
  mod: ModDetail;
  initialComments: ModComment[];
  initialBugs: BugReport[];
  initialRatingBreakdown?: RatingBreakdownDto | null;
  locale: Locale;
  dict: Dictionary;
}

const FILE_CATEGORY_LABELS: Record<number, string> = {
  1: 'Ana Dosya',
  2: 'Opsiyonel',
  3: 'Güncelleme',
  4: 'Eski Sürüm',
  5: 'Diğer',
};

const BUG_STATUS_LABELS: Record<number, { label: string; labelEn: string; cls: string }> = {
  1: { label: 'Açık', labelEn: 'Open', cls: 'text-bg-danger' },
  2: { label: 'İnceleniyor', labelEn: 'Investigating', cls: 'text-bg-warning' },
  3: { label: 'Çözüldü', labelEn: 'Fixed', cls: 'text-bg-success' },
  4: { label: 'Düzeltilmeyecek', labelEn: "Won't Fix", cls: 'text-bg-secondary' },
  5: { label: 'Tekrar', labelEn: 'Duplicate', cls: 'text-bg-info' },
};

export function ModDetailClient({
  mod,
  initialComments,
  initialBugs,
  initialRatingBreakdown = null,
  locale,
  dict,
}: ModDetailClientProps) {
  const { user, showToast } = useAppAuth();
  const { addItem, hasItem, openCart, isModOwned } = useCart();
  const { openCheckout } = useCheckout();

  const [activeTab, setActiveTab] = useState<'desc' | 'files' | 'deps' | 'screenshots' | 'comments' | 'bugs'>('desc');
  const [nsfwAccepted, setNsfwAccepted] = useState<boolean>(!mod.isAdultContent);

  useEffect(() => {
    if (!mod.isAdultContent) return;
    if (window.localStorage.getItem(STORAGE_KEYS.nsfwAccepted) === 'true' || user?.showAdultContent) {
      setNsfwAccepted(true);
    }
  }, [mod.isAdultContent, user?.showAdultContent]);

  useEffect(() => {
    saveRecentlyViewedMod({
      id: mod.id,
      gameSlug: mod.gameSlug,
      gameName: mod.gameName,
      slug: mod.slug,
      title: mod.title,
      thumbnailUrl: mod.thumbnailUrl,
      isPaid: mod.isPaid,
      priceCents: mod.priceCents,
    });
  }, [mod.id, mod.gameSlug, mod.gameName, mod.slug, mod.title, mod.thumbnailUrl, mod.isPaid, mod.priceCents]);

  const [endorseCount, setEndorseCount] = useState(mod.endorsementCount);
  const [followerCount, setFollowerCount] = useState<number>(0);
  const [isFollowingMod, setIsFollowingMod] = useState<boolean>(false);
  const [isFollowBusy, setIsFollowBusy] = useState<boolean>(false);
  const [comments, setComments] = useState<ModComment[]>(initialComments);
  const [ratingBreakdown, setRatingBreakdown] = useState<RatingBreakdownDto | null>(initialRatingBreakdown);
  const [bugs, setBugs] = useState<BugReport[]>(initialBugs);
  const [updatingBugId, setUpdatingBugId] = useState<string | null>(null);
  const [bugTitle, setBugTitle] = useState('');
  const [bugDesc, setBugDesc] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [nxmPreview, setNxmPreview] = useState<string | null>(null);
  const [reportOpen, setReportOpen] = useState(false);
  const [reportReason, setReportReason] = useState('');
  const [copiedKey, setCopiedKey] = useState<string | null>(null);
  const [previewFile, setPreviewFile] = useState<ModFile | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    void apiFetch<FollowModStatusResponse>(`${API_ROUTES.follows}/mods/${mod.id}/status`, {
      locale,
      skipAuth: !user,
      signal: controller.signal,
    })
      .then((res) => {
        if (typeof res?.followerCount === 'number') setFollowerCount(res.followerCount);
        setIsFollowingMod(Boolean(res?.isFollowing));
      })
      .catch(() => {
        // Gracefully keep defaults if follow status endpoint is unavailable.
      });
    return () => controller.abort();
  }, [mod.id, locale, user]);

  const refreshRatingBreakdown = useCallback(async () => {
    try {
      const res = await apiFetch<RatingBreakdownDto>(
        `${API_ROUTES.mods}/${mod.id}/rating-breakdown`,
        { locale, skipAuth: true }
      );
      if (res) setRatingBreakdown(res);
    } catch {
      // Keep current breakdown if refresh fails.
    }
  }, [mod.id, locale]);

  const isEn = locale === 'en';
  const priceCents = mod.priceCents ?? 0;
  const isPaid = Boolean(mod.isPaid) && priceCents > 0;
  const averageRating = ratingBreakdown?.averageRating ?? mod.averageRating ?? 0;
  const reviewCount = ratingBreakdown?.reviewCount ?? mod.reviewCount ?? 0;
  const primaryFile = mod.files.find((f) => f.isPrimary) ?? mod.files[0];
  const installGuide = getInstallGuide(mod.gameSlug);
  const verifyCommand = buildSha256VerifyCommand(primaryFile?.fileName ?? `${mod.slug}.zip`);
  const requiredDeps = mod.dependencies.filter((d) => d.type === 1);
  const canModerateMod = Boolean(
    user &&
      (user.id === mod.primaryAuthorId ||
        user.roles.some((r) => r === 'Moderator' || r === 'Admin'))
  );

  const cartItem: CartItem = {
    id: `mod-${mod.id}`,
    kind: 'mod',
    modId: mod.id,
    gameSlug: mod.gameSlug,
    modSlug: mod.slug,
    title: mod.title,
    priceCents,
    thumbnailUrl: mod.thumbnailUrl,
    authorName: mod.authorName,
  };
  const isOwnedInLibrary = isModOwned(mod.id);
  const isInCart = hasItem(cartItem.id);

  if (mod.isAdultContent && !nsfwAccepted) {
    return (
      <div className="mf-surface p-5 text-center my-4">
        <i className="bi bi-exclamation-triangle-fill text-danger fs-1 mb-3 d-block" aria-hidden="true" />
        <h1 className="h4 mb-2">{dict.mod.nsfwTitle}</h1>
        <p className="mf-muted mb-4">{dict.mod.nsfwBody}</p>
        <button
          type="button"
          className="btn btn-danger"
          onClick={() => {
            window.localStorage.setItem(STORAGE_KEYS.nsfwAccepted, 'true');
            setNsfwAccepted(true);
          }}
        >
          {dict.mod.nsfwConfirm}
        </button>
      </div>
    );
  }

  const copyText = async (value: string, key: string) => {
    try {
      await navigator.clipboard.writeText(value);
      setCopiedKey(key);
      showToast(dict.common.copied, 'info');
      window.setTimeout(() => setCopiedKey(null), 2000);
    } catch {
      showToast(isEn ? 'Could not copy to clipboard.' : 'Panoya kopyalanamadı.', 'warning');
    }
  };

  const handleManualDownload = async (fileId: string) => {
    setIsSubmitting(true);
    try {
      const link = await apiFetch<{ downloadUrl: string; fileName: string; sha256Hex?: string }>(
        `${API_ROUTES.files}/${fileId}/download-link`,
        { method: 'POST', locale }
      );
      const target = link.downloadUrl.startsWith('http') ? link.downloadUrl : `${API_BASE_URL}${link.downloadUrl}`;
      window.open(target, '_blank', 'noopener,noreferrer');
      showToast(
        isEn
          ? `${link.fileName} download link ready (verify X-Content-SHA256).`
          : `${link.fileName} indirme bağlantısı hazırlandı (X-Content-SHA256 ile doğrulayın).`
      );
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleNxmDownload = async (fileId: string) => {
    if (!user) {
      showToast(isEn ? 'Sign in to generate nxm:// links.' : 'nxm:// bağlantısı oluşturmak için giriş yapmalısınız.', 'warning');
      return;
    }
    setIsSubmitting(true);
    try {
      const res = await apiFetch<{ nxmUri: string }>(`${API_ROUTES.manager}/files/${fileId}/nxm-link`, {
        method: 'POST',
        locale,
      });
      setNxmPreview(res.nxmUri);
      showToast(isEn ? 'Signed nxm:// link generated.' : 'İmzalı nxm:// bağlantısı oluşturuldu.');
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleBuyNow = () => {
    if (isOwnedInLibrary) {
      showToast(dict.common.inLibrary, 'info');
      return;
    }
    if (!user) {
      showToast(isEn ? 'Sign in to purchase mods.' : 'Satın alma için giriş yapmalısınız.', 'warning');
      return;
    }
    openCheckout([cartItem], { clearCartOnSuccess: false });
  };

  const handleEndorse = async () => {
    if (!user) {
      showToast(isEn ? 'Sign in to endorse.' : 'Endorsement için giriş yapmalısınız.', 'warning');
      return;
    }
    setIsSubmitting(true);
    try {
      const res = await apiFetch<{ isEndorsed: boolean; endorsementCount: number }>(
        `${API_ROUTES.mods}/${mod.id}/endorse`,
        { method: 'POST', locale }
      );
      setEndorseCount(res.endorsementCount);
      showToast(res.isEndorsed ? (isEn ? 'Mod endorsed!' : 'Mod onaylandı!') : (isEn ? 'Endorsement removed.' : 'Onay geri alındı.'));
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'warning');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleToggleFollowMod = async () => {
    if (!user) {
      showToast(
        isEn ? 'Sign in to follow this mod.' : 'Bu modu takip etmek için giriş yapmalısınız.',
        'warning'
      );
      return;
    }
    setIsFollowBusy(true);
    try {
      const res = await apiFetch<{ isFollowing: boolean }>(`${API_ROUTES.follows}/toggle`, {
        method: 'POST',
        locale,
        body: JSON.stringify({ targetType: 1, targetId: mod.id }),
      });
      const nextState = Boolean(res.isFollowing);
      setIsFollowingMod(nextState);
      setFollowerCount((prev) => Math.max(0, prev + (nextState ? 1 : -1)));
      showToast(
        nextState
          ? isEn
            ? 'Added to your wishlist / follows!'
            : 'Takip listenize eklendi!'
          : isEn
            ? 'Removed from follows.'
            : 'Takipten çıkarıldı.',
        'info'
      );
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsFollowBusy(false);
    }
  };

  const handleUpdateBugStatus = async (bugId: string, nextStatus: number) => {
    setUpdatingBugId(bugId);
    try {
      const updated = await apiFetch<BugReport>(`${API_ROUTES.bugs}/${bugId}/status`, {
        method: 'PATCH',
        locale,
        body: JSON.stringify({ status: nextStatus }),
      });
      setBugs((prev) => prev.map((b) => (b.id === bugId ? { ...b, status: updated.status } : b)));
      showToast(isEn ? 'Bug status updated.' : 'Hata durumu güncellendi.', 'success');
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setUpdatingBugId(null);
    }
  };

  const handleAddBug = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!bugTitle.trim() || !bugDesc.trim()) return;
    setIsSubmitting(true);
    try {
      const created = await apiFetch<BugReport>(`${API_ROUTES.mods}/${mod.id}/bugs`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          title: bugTitle.trim(),
          description: bugDesc.trim(),
          gameVersion: mod.compatibleGameVersions[0] ?? null,
          modVersion: mod.currentVersion,
        }),
      });
      setBugs((prev) => [created, ...prev]);
      setBugTitle('');
      setBugDesc('');
      showToast(isEn ? 'Bug report submitted.' : 'Hata raporu oluşturuldu.');
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleReport = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reportReason.trim()) return;
    try {
      await apiFetch(API_ROUTES.reports, {
        method: 'POST',
        locale,
        body: JSON.stringify({ targetType: 1, targetId: mod.id, reason: reportReason.trim(), details: null }),
      });
      setReportOpen(false);
      setReportReason('');
      showToast(isEn ? 'Report sent to moderation queue.' : 'Şikâyet moderasyon kuyruğuna iletildi.');
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    }
  };

  const guideSteps = isEn ? installGuide.stepsEn : installGuide.stepsTr;
  const guideNote = isEn ? installGuide.notesEn : installGuide.notesTr;

  return (
    <div className="d-flex flex-column gap-4">
      <section className="mf-hero mf-hero-media p-3 p-md-4">
        {mod.thumbnailUrl && isSafeHttpUrl(mod.thumbnailUrl) && (
          <>
            <img src={mod.thumbnailUrl} alt={mod.title} className="mf-media-cover" />
            <div className="mf-hero-scrim" aria-hidden="true" />
          </>
        )}
        <div className="mf-media-foreground row g-4 align-items-start">
          <div className="col-12 col-lg-8 min-w-0">
            <div className="d-flex flex-wrap gap-2 mb-2">
              <span className="badge mf-badge-accent">{mod.gameName}</span>
              <span className="badge text-bg-secondary">v{mod.currentVersion}</span>
              <span className={`badge ${isPaid ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                {isPaid ? formatPrice(priceCents, locale) : dict.common.free}
              </span>
              {mod.isAdultContent && <span className="badge text-bg-danger">{dict.common.nsfwBadge}</span>}
              {primaryFile?.scanStatus === 3 && (
                <span className="badge mf-badge-clean">
                  <i className="bi bi-shield-check me-1" aria-hidden="true" />
                  {dict.common.cleanScan}
                </span>
              )}
            </div>
            <h1 className="h2 fw-bold mb-2">{mod.title}</h1>
            <p className="mf-muted mb-3">{mod.summary}</p>
            <div className="d-flex flex-wrap gap-4 small">
              <span>
                <strong>{dict.common.author}:</strong>{' '}
                <Link
                  href={`/${locale}/users/${mod.primaryAuthorId}`}
                  className="text-warning text-decoration-none fw-semibold"
                >
                  {mod.authorName}
                </Link>
              </span>
              <span><strong>{dict.common.downloads}:</strong> {formatCompactNumber(mod.totalDownloads)}</span>
              <span><strong>{dict.common.uniqueDownloads}:</strong> {formatCompactNumber(mod.uniqueDownloads)}</span>
              <span><strong>{dict.common.endorsements}:</strong> {formatCompactNumber(endorseCount)}</span>
              <span>
                <i className="bi bi-heart-fill text-danger me-1" aria-hidden="true" />
                {formatCompactNumber(followerCount)}
              </span>
              {averageRating > 0 && (
                <span className="text-warning">
                  <i className="bi bi-star-fill me-1" aria-hidden="true" />
                  <strong>{averageRating.toFixed(1)}</strong> ({reviewCount})
                </span>
              )}
            </div>
          </div>

          <div className="col-12 col-lg-4 min-w-0 d-flex flex-column gap-2">
            {requiredDeps.length > 0 && (
              <div className="alert alert-warning py-2 px-3 small mb-1 d-flex flex-column gap-1" role="alert">
                <div className="fw-bold d-flex align-items-center gap-1">
                  <i className="bi bi-exclamation-triangle-fill" aria-hidden="true" />
                  <span>
                    {isEn
                      ? `Requires ${requiredDeps.length} dependency mod(s)`
                      : `${requiredDeps.length} zorunlu bağımlılık gerekiyor`}
                  </span>
                </div>
                <div className="text-truncate">
                  {requiredDeps
                    .slice(0, 2)
                    .map((d) => d.externalName ?? d.requiredModId ?? 'Mod')
                    .join(', ')}
                  {requiredDeps.length > 2 ? ` +${requiredDeps.length - 2}` : ''}
                </div>
                <button
                  type="button"
                  className="btn btn-link btn-sm p-0 text-start text-dark fw-semibold text-decoration-underline"
                  onClick={() => setActiveTab('deps')}
                >
                  {isEn ? 'View dependencies →' : 'Bağımlılıkları gör →'}
                </button>
              </div>
            )}

            {isPaid && (
              isOwnedInLibrary ? (
                <Link href={`/${locale}/library`} className="btn btn-success mb-1">
                  <i className="bi bi-check2-circle me-2" aria-hidden="true" />
                  {dict.common.inLibrary}
                </Link>
              ) : (
                <div className="d-flex flex-column gap-2 mb-1">
                  <button type="button" className="btn mf-btn-accent" onClick={handleBuyNow}>
                    <i className="bi bi-credit-card me-2" aria-hidden="true" />
                    {dict.common.buyNow} — {formatPrice(priceCents, locale)}
                  </button>
                  <button
                    type="button"
                    className={`btn btn-sm ${isInCart ? 'btn-success' : 'btn-outline-warning'}`}
                    onClick={() => (isInCart ? openCart() : addItem(cartItem))}
                  >
                    <i className={`bi ${isInCart ? 'bi-cart-check' : 'bi-cart-plus'} me-1`} aria-hidden="true" />
                    {isInCart ? dict.common.inCart : dict.common.addToCart}
                  </button>
                </div>
              )
            )}

            {primaryFile && (
              <>
                <button
                  type="button"
                  className={`btn ${isPaid ? 'btn-outline-warning btn-sm' : 'mf-btn-accent'}`}
                  disabled={isSubmitting}
                  onClick={() => handleNxmDownload(primaryFile.id)}
                >
                  <i className="bi bi-lightning-charge me-1" aria-hidden="true" />
                  {dict.mod.managerDownload}
                </button>
                <button
                  type="button"
                  className={`btn btn-outline-light ${isPaid ? 'btn-sm' : ''}`}
                  disabled={isSubmitting}
                  onClick={() => handleManualDownload(primaryFile.id)}
                >
                  <i className="bi bi-download me-1" aria-hidden="true" />
                  {dict.mod.manualDownload} ({formatBytes(primaryFile.fileSizeBytes)})
                </button>
              </>
            )}

            <Link
              href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}/versions`}
              className="btn btn-outline-info btn-sm"
            >
              <i className="bi bi-clock-history me-1" aria-hidden="true" />
              {dict.mod.versionHistory} ({mod.files.length})
            </Link>

            <div className="d-flex flex-wrap gap-2">
              <button type="button" className="btn btn-outline-warning flex-grow-1 btn-sm" onClick={handleEndorse} disabled={isSubmitting}>
                <i className="bi bi-hand-thumbs-up me-1" aria-hidden="true" />
                {dict.mod.endorse}
              </button>
              <button
                type="button"
                className={`btn btn-sm ${isFollowingMod ? 'btn-danger' : 'btn-outline-danger'}`}
                onClick={() => void handleToggleFollowMod()}
                disabled={isFollowBusy}
                aria-pressed={isFollowingMod}
              >
                <i className={`bi ${isFollowingMod ? 'bi-heart-fill' : 'bi-heart'} me-1`} aria-hidden="true" />
                {isFollowingMod ? (isEn ? 'Following' : 'Takipte') : isEn ? 'Follow' : 'Takip Et'} ({formatCompactNumber(followerCount)})
              </button>
              <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => setReportOpen((v) => !v)} aria-label={dict.mod.report}>
                <i className="bi bi-flag" aria-hidden="true" />
              </button>
            </div>
          </div>
        </div>

        {nxmPreview && (
          <div className="alert alert-info mt-3 mb-0 small d-flex flex-column gap-1">
            <strong>nxm:// Deep Link:</strong>
            <code className="text-break">{nxmPreview}</code>
          </div>
        )}

        {reportOpen && (
          <form onSubmit={handleReport} className="mf-elevated p-3 mt-3 d-flex flex-column flex-sm-row gap-2">
            <label htmlFor="reportReason" className="visually-hidden">Şikâyet nedeni</label>
            <input
              id="reportReason"
              type="text"
              className="form-control form-control-sm"
              placeholder={isEn ? 'Describe reason for report...' : 'Şikâyet nedenini yazın...'}
              value={reportReason}
              onChange={(e) => setReportReason(e.target.value)}
              required
            />
            <button type="submit" className="btn btn-danger btn-sm">{dict.common.submit}</button>
          </form>
        )}
      </section>

      <ul className="nav nav-tabs flex-wrap" role="tablist">
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'desc' ? 'active' : ''}`} onClick={() => setActiveTab('desc')}>
            {dict.mod.descTab}
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'files' ? 'active' : ''}`} onClick={() => setActiveTab('files')}>
            {dict.mod.filesTab} ({mod.files.length})
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'deps' ? 'active' : ''}`} onClick={() => setActiveTab('deps')}>
            {dict.mod.depsTab} ({mod.dependencies.length + mod.conflicts.length})
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'screenshots' ? 'active' : ''}`} onClick={() => setActiveTab('screenshots')}>
            {dict.mod.screenshotsTab}
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'comments' ? 'active' : ''}`} onClick={() => setActiveTab('comments')}>
            {dict.mod.commentsTab} ({comments.length})
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'bugs' ? 'active' : ''}`} onClick={() => setActiveTab('bugs')}>
            {dict.mod.bugsTab} ({bugs.length})
          </button>
        </li>
      </ul>

      <section className="mf-surface p-3 p-md-4">
        {activeTab === 'desc' && (
          <div className="d-flex flex-column gap-4 min-w-0">
            <SafeMarkdown content={mod.descriptionMarkdown} />

            <div className="mf-elevated p-3 p-md-4 d-flex flex-column gap-3">
              <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                <h2 className="h5 mb-0 d-flex align-items-center gap-2">
                  <i className="bi bi-wrench-adjustable-circle text-warning" aria-hidden="true" />
                  <span>{dict.mod.installInstructions} — {installGuide.gameName}</span>
                </h2>
                <span className="badge mf-badge-clean">{installGuide.recommendedManager}</span>
              </div>

              <div className="small mf-muted text-break">
                <strong>{isEn ? 'Target Directory:' : 'Hedef Klasör:'}</strong>{' '}
                <code className="text-break">{installGuide.targetFolder}</code>
              </div>

              <ol className="mb-0 small d-flex flex-column gap-2 ps-3">
                {guideSteps.map((step, idx) => (
                  <li key={idx} className="text-break">{step}</li>
                ))}
              </ol>

              {mod.installInstructions && (
                <div className="border-top pt-2 small mf-muted text-break" style={{ borderColor: 'var(--mf-border)' }}>
                  <strong className="text-body">{isEn ? 'Author Note:' : 'Yazar Notu:'}</strong> {mod.installInstructions}
                </div>
              )}

              <div className="p-3 rounded" style={{ backgroundColor: 'var(--mf-bg-canvas)', border: '1px solid var(--mf-border)' }}>
                <div className="d-flex justify-content-between align-items-center gap-2 mb-1">
                  <span className="small fw-semibold">
                    <i className="bi bi-terminal me-1 text-info" aria-hidden="true" />
                    {dict.mod.verifySha256}
                  </span>
                  <button
                    type="button"
                    className="btn btn-outline-secondary btn-sm py-0"
                    onClick={() => void copyText(verifyCommand, 'ps-hash')}
                  >
                    <i className={`bi ${copiedKey === 'ps-hash' ? 'bi-check2' : 'bi-clipboard'} me-1`} aria-hidden="true" />
                    {copiedKey === 'ps-hash' ? dict.common.copied : dict.common.copy}
                  </button>
                </div>
                <code className="small text-break d-block">{verifyCommand}</code>
                {primaryFile?.sha256Hex && (
                  <div className="small mf-muted mt-2 text-break">
                    {isEn ? 'Expected SHA-256:' : 'Beklenen SHA-256:'} <code className="text-break">{primaryFile.sha256Hex}</code>
                  </div>
                )}
              </div>

              <p className="small mf-muted mb-0 text-break">
                <i className="bi bi-info-circle me-1" aria-hidden="true" />
                {guideNote}
              </p>
            </div>

            {mod.changelogMarkdown && (
              <div className="mf-elevated p-3">
                <h2 className="h6">Changelog</h2>
                <SafeMarkdown content={mod.changelogMarkdown} className="small mf-muted" />
              </div>
            )}
          </div>
        )}

        {activeTab === 'files' && (
          <div className="d-flex flex-column gap-3">
            <div className="d-flex justify-content-between align-items-center flex-wrap gap-2">
              <span className="small mf-muted">
                {isEn
                  ? 'Downloads return X-Content-SHA256 headers for client integrity verification.'
                  : 'İndirmeler bütünlük kontrolü için X-Content-SHA256 başlığını döndürür.'}
              </span>
              <Link href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}/versions`} className="btn btn-outline-info btn-sm">
                <i className="bi bi-clock-history me-1" aria-hidden="true" />
                {dict.mod.versionHistory}
              </Link>
            </div>

            {mod.files.map((file) => (
              <div key={file.id} className="mf-elevated p-3 d-flex flex-column flex-md-row justify-content-between align-items-md-center gap-3">
                <div className="min-w-0">
                  <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                    <strong>{file.displayName}</strong>
                    <span className="badge text-bg-secondary">{FILE_CATEGORY_LABELS[file.category] ?? 'Diğer'}</span>
                    <span className={`badge ${file.scanStatus === 3 ? 'mf-badge-clean' : file.scanStatus === 4 ? 'text-bg-danger' : 'text-bg-secondary'}`}>
                      {file.scanStatus === 3 ? dict.common.cleanScan : file.scanStatus === 4 ? dict.common.infectedScan : file.scanStatus === 5 ? (isEn ? 'Failed' : 'Başarısız') : dict.common.pendingScan}
                    </span>
                  </div>
                  <div className="small mf-muted text-break">
                    v{file.version} • {formatBytes(file.fileSizeBytes)} • SHA-256:{' '}
                    <code className="small">{file.sha256Hex.slice(0, 16)}…</code>
                    <button
                      type="button"
                      className="btn btn-link btn-sm py-0 px-1 text-decoration-none"
                      onClick={() => void copyText(file.sha256Hex, file.id)}
                    >
                      {copiedKey === file.id ? dict.common.copied : dict.common.copy}
                    </button>
                  </div>
                </div>
                <div className="d-flex flex-wrap gap-2 flex-shrink-0">
                  <button
                    type="button"
                    className="btn btn-sm btn-outline-info"
                    onClick={() => setPreviewFile(file)}
                  >
                    <i className="bi bi-folder2-open me-1" aria-hidden="true" />
                    {isEn ? 'Preview Contents' : 'İçeriği Önizle'}
                  </button>
                  <button type="button" className="btn btn-sm mf-btn-accent" onClick={() => handleNxmDownload(file.id)} disabled={isSubmitting}>
                    nxm://
                  </button>
                  <button type="button" className="btn btn-sm btn-outline-light" onClick={() => handleManualDownload(file.id)} disabled={isSubmitting}>
                    {dict.mod.manualDownload}
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}

        {activeTab === 'deps' && (
          <div className="d-flex flex-column gap-4">
            <ModDependencyGraph
              modTitle={mod.title}
              modVersion={mod.currentVersion}
              dependencies={mod.dependencies}
              conflicts={mod.conflicts}
              locale={locale}
            />

            <div className="row g-4 pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
              <div className="col-12 col-md-6">
                <h2 className="h6 mb-3">{dict.mod.requirements}</h2>
                {mod.dependencies.length === 0 ? (
                  <p className="small mf-muted">{isEn ? 'No extra dependencies listed.' : 'Ek bağımlılık belirtilmemiş.'}</p>
                ) : (
                  <ul className="list-group list-group-flush">
                    {mod.dependencies.map((d) => {
                      const label = d.externalName ?? d.requiredModId ?? (isEn ? 'Dependency' : 'Bağımlılık');
                      const hasSafeExternal = Boolean(d.externalUrl && isSafeHttpUrl(d.externalUrl));
                      return (
                        <li key={d.id} className="list-group-item bg-transparent px-0">
                          {hasSafeExternal && d.externalUrl ? (
                            <a
                              href={d.externalUrl}
                              target="_blank"
                              rel="noopener noreferrer"
                              className="fw-semibold text-decoration-none text-info"
                            >
                              {label}
                              <i className="bi bi-box-arrow-up-right ms-1 small" aria-hidden="true" />
                            </a>
                          ) : d.requiredModId ? (
                            <Link
                              href={`/${locale}/mods/${encodeURIComponent(d.requiredModId)}`}
                              className="fw-semibold text-decoration-none text-info"
                            >
                              {label}
                            </Link>
                          ) : (
                            <strong>{label}</strong>
                          )}
                          {d.notes && <div className="small mf-muted">{d.notes}</div>}
                        </li>
                      );
                    })}
                  </ul>
                )}
              </div>
              <div className="col-12 col-md-6">
                <h2 className="h6 mb-3">{dict.mod.conflicts}</h2>
                {mod.conflicts.length === 0 ? (
                  <p className="small mf-muted">{isEn ? 'No known conflicts reported.' : 'Bilinen çakışma bildirilmemiş.'}</p>
                ) : (
                  <ul className="list-group list-group-flush">
                    {mod.conflicts.map((c) => {
                      const label = c.externalName ?? c.conflictingModId ?? (isEn ? 'Conflicting Mod' : 'Çakışan Mod');
                      return (
                        <li key={c.id} className="list-group-item bg-transparent px-0">
                          {c.conflictingModId ? (
                            <Link
                              href={`/${locale}/mods/${encodeURIComponent(c.conflictingModId)}`}
                              className="fw-semibold text-warning text-decoration-none"
                            >
                              {label}
                            </Link>
                          ) : (
                            <strong className="text-warning">{label}</strong>
                          )}
                          <div className="small mf-muted">{c.reason}</div>
                        </li>
                      );
                    })}
                  </ul>
                )}
              </div>
            </div>
          </div>
        )}

        {activeTab === 'screenshots' && (
          <ModScreenshotsTab modId={mod.id} locale={locale} />
        )}

        {activeTab === 'comments' && (
          <ModCommentsTab
            modId={mod.id}
            comments={comments}
            ratingBreakdown={ratingBreakdown}
            canModerateMod={canModerateMod}
            locale={locale}
            dict={dict}
            onCommentsChange={setComments}
            onRefreshBreakdown={refreshRatingBreakdown}
          />
        )}

        {activeTab === 'bugs' && (
          <div className="d-flex flex-column gap-3">
            {user && (
              <form onSubmit={handleAddBug} className="mf-elevated p-3 d-flex flex-column gap-2">
                <h2 className="h6 mb-1">{isEn ? 'New Bug Report' : 'Yeni Hata Raporu'}</h2>
                <label htmlFor="bugTitle" className="visually-hidden">{isEn ? 'Bug title' : 'Başlık'}</label>
                <input
                  id="bugTitle"
                  type="text"
                  className="form-control form-control-sm"
                  placeholder={isEn ? 'Title' : 'Başlık'}
                  value={bugTitle}
                  onChange={(e) => setBugTitle(e.target.value)}
                  required
                />
                <label htmlFor="bugDesc" className="visually-hidden">{isEn ? 'Reproduction steps' : 'Yeniden üretme adımları'}</label>
                <textarea
                  id="bugDesc"
                  className="form-control form-control-sm"
                  rows={2}
                  placeholder={isEn ? 'Steps to reproduce...' : 'Yeniden üretme adımları...'}
                  value={bugDesc}
                  onChange={(e) => setBugDesc(e.target.value)}
                  required
                />
                <button type="submit" className="btn mf-btn-accent btn-sm align-self-end" disabled={isSubmitting}>
                  {dict.common.create}
                </button>
              </form>
            )}
            {bugs.map((bug) => {
              const statusMeta = BUG_STATUS_LABELS[bug.status] ?? { label: 'Açık', labelEn: 'Open', cls: 'text-bg-secondary' };
              return (
                <div key={bug.id} className="mf-elevated p-3">
                  <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-1">
                    <strong>{bug.title}</strong>
                    <div className="d-flex align-items-center gap-2">
                      {canModerateMod ? (
                        <>
                          <label htmlFor={`bug-status-${bug.id}`} className="visually-hidden">
                            {isEn ? 'Bug status' : 'Hata durumu'}
                          </label>
                          <select
                            id={`bug-status-${bug.id}`}
                            className="form-select form-select-sm"
                            style={{ width: 'auto' }}
                            value={bug.status}
                            disabled={updatingBugId === bug.id}
                            onChange={(e) => void handleUpdateBugStatus(bug.id, Number(e.target.value))}
                          >
                            {Object.entries(BUG_STATUS_LABELS).map(([value, meta]) => (
                              <option key={value} value={value}>
                                {isEn ? meta.labelEn : meta.label}
                              </option>
                            ))}
                          </select>
                        </>
                      ) : (
                        <span className={`badge ${statusMeta.cls}`}>
                          {isEn ? statusMeta.labelEn : statusMeta.label}
                        </span>
                      )}
                    </div>
                  </div>
                  <p className="small mf-muted mb-1">{bug.description}</p>
                  <div className="small mf-muted">
                    {isEn ? 'Reported by' : 'Bildiren'}: {bug.reporterNameSnapshot} • v{bug.modVersion ?? '-'}
                  </div>
                </div>
              );
            })}
          </div>
        )}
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
