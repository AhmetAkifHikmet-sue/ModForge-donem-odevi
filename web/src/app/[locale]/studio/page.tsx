'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useRef, useState } from 'react';
import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type {
  CreatorWalletSummary,
  GameDetail,
  GameSummary,
  ModAnalytics,
  ModDetail,
  ModSummary,
  PagedResponse,
  WalletAnalytics,
} from '@/lib/api/contracts';

function getPayoutStatusMeta(status: number, isEn: boolean): { label: string; cls: string } {
  switch (status) {
    case 1:
      return { label: isEn ? 'Pending' : 'Beklemede', cls: 'text-bg-warning' };
    case 2:
      return { label: isEn ? 'Paid' : 'Ödendi', cls: 'mf-badge-clean' };
    case 3:
      return { label: isEn ? 'Rejected' : 'Reddedildi', cls: 'text-bg-danger' };
    default:
      return { label: String(status), cls: 'text-bg-secondary' };
  }
}

export default function StudioPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();

  const [activeTab, setActiveTab] = useState<'mods' | 'wallet' | 'modpack'>('mods');
  const [myMods, setMyMods] = useState<ModSummary[]>([]);
  const [games, setGames] = useState<GameSummary[]>([]);
  const [selectedGame, setSelectedGame] = useState<GameDetail | null>(null);
  const [analytics, setAnalytics] = useState<ModAnalytics | null>(null);
  const [wallet, setWallet] = useState<CreatorWalletSummary | null>(null);
  const [walletAnalytics, setWalletAnalytics] = useState<WalletAnalytics | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const hasSelectedGameRef = useRef(false);

  // Create Mod form
  const [title, setTitle] = useState('');
  const [summary, setSummary] = useState('');
  const [description, setDescription] = useState('');
  const [thumbnailUrl, setThumbnailUrl] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [version, setVersion] = useState('1.0.0');
  const [isAdult, setIsAdult] = useState(false);
  const [isPaid, setIsPaid] = useState(false);
  const [priceAmount, setPriceAmount] = useState('4.99');
  const [file, setFile] = useState<File | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  // Payout form
  const [payoutAmount, setPayoutAmount] = useState('');
  const [payoutIban, setPayoutIban] = useState('');
  const [isRequestingPayout, setIsRequestingPayout] = useState(false);

  // Create ModPack form
  const [packTitle, setPackTitle] = useState('');
  const [packDesc, setPackDesc] = useState('');
  const [packDiscount, setPackDiscount] = useState('20');
  const [packModIds, setPackModIds] = useState<string[]>([]);
  const [isCreatingPack, setIsCreatingPack] = useState(false);

  const loadData = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const [modsRes, gamesRes] = await Promise.all([
        apiFetch<PagedResponse<ModSummary>>(`${API_ROUTES.myMods}?pageSize=50`, { locale }),
        apiFetch<PagedResponse<GameSummary>>(`${API_ROUTES.games}?pageSize=50`, { locale, skipAuth: true }),
      ]);
      setMyMods(modsRes.items);
      setGames(gamesRes.items);
      if (gamesRes.items.length > 0 && !hasSelectedGameRef.current) {
        hasSelectedGameRef.current = true;
        const detail = await apiFetch<GameDetail>(`${API_ROUTES.games}/${gamesRes.items[0].slug}`, {
          locale,
          skipAuth: true,
        });
        setSelectedGame(detail);
        setCategoryId(detail.categories[0]?.id ?? '');
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : isEn ? 'Could not load studio data.' : 'Veriler alınamadı.');
    } finally {
      setIsLoading(false);
    }
  }, [isEn, locale]);

  const loadWallet = useCallback(async () => {
    try {
      const [summaryRes, analyticsRes] = await Promise.all([
        apiFetch<CreatorWalletSummary>(API_ROUTES.wallet.summary, { locale }),
        apiFetch<WalletAnalytics>(`${API_ROUTES.wallet.analytics}?days=30`, { locale }),
      ]);
      setWallet(summaryRes);
      setWalletAnalytics(analyticsRes);
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Wallet data unavailable.' : 'Cüzdan verileri alınamadı.', 'danger');
    }
  }, [isEn, locale, showToast]);

  useEffect(() => {
    if (user) {
      void loadData();
    } else {
      setIsLoading(false);
    }
  }, [user, loadData]);

  useEffect(() => {
    if (user && activeTab === 'wallet' && !wallet) {
      void loadWallet();
    }
  }, [user, activeTab, wallet, loadWallet]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'Creator Studio' : 'İçerik Üretici Stüdyosu'}
        hint={
          isEn
            ? 'Sign in to publish mods, manage revenue, create ModPacks, and message players.'
            : 'Mod yüklemek, gelirlerinizi yönetmek, ModPaketi oluşturmak ve oyunculara mesaj atmak için giriş yapın.'
        }
        icon="bi-easel2"
      />
    );
  }

  const handleGameChange = async (slug: string) => {
    const detail = await apiFetch<GameDetail>(`${API_ROUTES.games}/${slug}`, { locale, skipAuth: true });
    setSelectedGame(detail);
    setCategoryId(detail.categories[0]?.id ?? '');
  };

  const handleCreateMod = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedGame || !categoryId) return;
    setIsSubmitting(true);
    try {
      const parsedPrice = Number.parseFloat(priceAmount.replace(',', '.'));
      const priceCents = isPaid && Number.isFinite(parsedPrice) && parsedPrice > 0 ? Math.round(parsedPrice * 100) : 0;

      const created = await apiFetch<ModDetail>(API_ROUTES.mods, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          gameId: selectedGame.id,
          categoryId,
          title: title.trim(),
          summary: summary.trim(),
          descriptionMarkdown: description.trim() || summary.trim(),
          changelogMarkdown: `### v${version}\n- İlk sürüm`,
          installInstructions: 'Mod Yöneticisi veya manuel arşiv çıkarımı.',
          thumbnailUrl: thumbnailUrl.trim() || null,
          currentVersion: version,
          isAdultContent: isAdult,
          isPaid: isPaid && priceCents > 0,
          priceCents,
          publishImmediately: true,
          redistributionPolicy: 2,
          permissionsNote: null,
          tags: isPaid ? ['community', 'premium'] : ['community'],
          compatibleGameVersions: selectedGame.versions[0] ? [selectedGame.versions[0].versionLabel] : [],
        }),
      });

      if (file) {
        const init = await apiFetch<{ uploadId: string }>(`${API_ROUTES.files}/uploads/init`, {
          method: 'POST',
          locale,
          body: JSON.stringify({
            modId: created.id,
            fileName: file.name,
            contentType: file.type || 'application/octet-stream',
            expectedSizeBytes: file.size,
            totalChunks: 1,
          }),
        });
        await apiFetch(`${API_ROUTES.files}/uploads/${init.uploadId}/chunks/0`, {
          method: 'PUT',
          locale,
          body: file,
          headers: { 'Content-Type': 'application/octet-stream' },
        });
        const completed = await apiFetch<{ storageKey: string; sizeBytes: number; sha256Hex: string }>(
          `${API_ROUTES.files}/uploads/${init.uploadId}/complete`,
          { method: 'POST', locale }
        );
        await apiFetch(`${API_ROUTES.mods}/${created.id}/files`, {
          method: 'POST',
          locale,
          body: JSON.stringify({
            displayName: `${created.title} (${version})`,
            fileName: file.name,
            version,
            category: 1,
            description: 'Ana kurulum dosyası',
            changelog: 'İlk yükleme',
            storageKey: completed.storageKey,
            fileSizeBytes: completed.sizeBytes,
            sha256Hex: completed.sha256Hex,
            isPrimary: true,
          }),
        });
      }

      setTitle('');
      setSummary('');
      setDescription('');
      setThumbnailUrl('');
      setIsPaid(false);
      setFile(null);
      await loadData();
      showToast(isEn ? 'Mod published and queued for scan.' : 'Mod yayınlandı ve tarama kuyruğuna alındı.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Could not create mod.' : 'Mod oluşturulamadı.', 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleLoadAnalytics = async (modId: string) => {
    try {
      const data = await apiFetch<ModAnalytics>(`${API_ROUTES.studio}/mods/${modId}/analytics?days=30`, { locale });
      setAnalytics(data);
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Analytics unavailable.' : 'Analitik alınamadı.', 'danger');
    }
  };

  const handleRequestPayout = async (e: React.FormEvent) => {
    e.preventDefault();
    const numericAmount = Number.parseFloat(payoutAmount.replace(',', '.'));
    if (!Number.isFinite(numericAmount) || numericAmount <= 0) {
      showToast(isEn ? 'Enter a valid payout amount.' : 'Geçerli bir çekim tutarı girin.', 'warning');
      return;
    }
    setIsRequestingPayout(true);
    try {
      await apiFetch(API_ROUTES.wallet.payout, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          amountCents: Math.round(numericAmount * 100),
          destination: payoutIban.trim(),
        }),
      });
      setPayoutAmount('');
      setPayoutIban('');
      await loadWallet();
      showToast(isEn ? 'Payout request submitted.' : 'Ödeme çekim talebi oluşturuldu.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Payout request failed.' : 'Talep oluşturulamadı.', 'danger');
    } finally {
      setIsRequestingPayout(false);
    }
  };

  const togglePackMod = (modId: string) => {
    setPackModIds((prev) =>
      prev.includes(modId) ? prev.filter((id) => id !== modId) : [...prev, modId]
    );
  };

  const handleCreateModPack = async (e: React.FormEvent) => {
    e.preventDefault();
    if (packModIds.length < 2) {
      showToast(isEn ? 'Select at least 2 mods for a bundle.' : 'Bir ModPaketi için en az 2 mod seçin.', 'warning');
      return;
    }
    const firstMod = myMods.find((m) => packModIds.includes(m.id));
    const packGameSlug = firstMod?.gameSlug ?? selectedGame?.slug;
    if (!packGameSlug) {
      showToast(isEn ? 'Could not determine game slug for this bundle.' : 'Paket için oyun bilgisi belirlenemedi.', 'warning');
      return;
    }
    setIsCreatingPack(true);
    try {
      await apiFetch(API_ROUTES.modpacks, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          title: packTitle.trim(),
          description: packDesc.trim(),
          thumbnailUrl: firstMod?.thumbnailUrl ?? null,
          gameSlug: packGameSlug,
          discountPercent: Number.parseInt(packDiscount, 10) || 15,
          priceCents: 0,
          isPublished: true,
          modIds: packModIds,
        }),
      });
      setPackTitle('');
      setPackDesc('');
      setPackModIds([]);
      showToast(isEn ? 'ModPack published!' : 'ModPaketi oluşturuldu ve yayına alındı!');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Could not create ModPack.' : 'ModPaketi oluşturulamadı.', 'danger');
    } finally {
      setIsCreatingPack(false);
    }
  };

  const revenueSeries = walletAnalytics?.dailySeries ?? [];
  const availableCents = wallet?.availableBalanceCents ?? 0;
  const recentPayouts = (wallet?.recentTransactions ?? []).filter((t) => t.type === 2);

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-0">{isEn ? 'Creator Studio' : 'İçerik Üretici Stüdyosu'}</h1>
          <p className="small mf-muted mb-0">
            {isEn ? 'Publish free/paid mods, manage 85%/15% earnings, and bundle ModPacks.' : 'Ücretsiz/ücretli mod yayınlayın, %85/%15 gelirinizi yönetin ve ModPaketi oluşturun.'}
          </p>
        </div>
        <Link href={`/${locale}/studio/messages`} className="btn mf-btn-accent btn-sm">
          <i className="bi bi-megaphone me-1" aria-hidden="true" />
          {isEn ? 'Message Players' : 'Oyunculara Mesaj'}
        </Link>
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadData()} />}

      <ul className="nav nav-tabs" role="tablist">
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'mods' ? 'active' : ''}`} onClick={() => setActiveTab('mods')}>
            <i className="bi bi-cloud-upload me-1" aria-hidden="true" />
            {isEn ? 'Mods & Upload' : 'Modlarım & Yükleme'}
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'wallet' ? 'active' : ''}`} onClick={() => setActiveTab('wallet')}>
            <i className="bi bi-wallet2 me-1" aria-hidden="true" />
            {isEn ? 'Wallet & Revenue (85/15)' : 'Cüzdan & Gelir (%85/%15)'}
          </button>
        </li>
        <li className="nav-item">
          <button type="button" className={`nav-link ${activeTab === 'modpack' ? 'active' : ''}`} onClick={() => setActiveTab('modpack')}>
            <i className="bi bi-boxes me-1" aria-hidden="true" />
            {isEn ? 'Create ModPack' : 'ModPaketi Oluştur'}
          </button>
        </li>
      </ul>

      {activeTab === 'mods' && (
        <div className="row g-4">
          <div className="col-12 col-lg-6">
            <form onSubmit={handleCreateMod} className="mf-surface p-4 d-flex flex-column gap-3">
              <h2 className="h5 mb-0">{isEn ? 'New Mod Upload Wizard' : 'Yeni Mod Yükleme Sihirbazı'}</h2>
              <div>
                <label htmlFor="stGame" className="form-label small">{isEn ? 'Game' : 'Oyun'}</label>
                <select id="stGame" className="form-select" value={selectedGame?.slug ?? ''} onChange={(e) => void handleGameChange(e.target.value)}>
                  {games.map((g) => <option key={g.id} value={g.slug}>{g.name}</option>)}
                </select>
              </div>
              <div>
                <label htmlFor="stCat" className="form-label small">{isEn ? 'Category' : 'Kategori'}</label>
                <select id="stCat" className="form-select" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
                  {selectedGame?.categories.map((c) => <option key={c.id} value={c.id}>{isEn ? c.nameEn : c.nameTr}</option>)}
                </select>
              </div>
              <div>
                <label htmlFor="stTitle" className="form-label small">{isEn ? 'Mod Title' : 'Mod Başlığı'}</label>
                <input id="stTitle" className="form-control" value={title} onChange={(e) => setTitle(e.target.value)} required />
              </div>
              <div>
                <label htmlFor="stSummary" className="form-label small">{isEn ? 'Short Summary' : 'Kısa Özet'}</label>
                <input id="stSummary" className="form-control" value={summary} onChange={(e) => setSummary(e.target.value)} required />
              </div>
              <div>
                <label htmlFor="stDesc" className="form-label small">{isEn ? 'Detailed Description' : 'Detaylı Açıklama'}</label>
                <textarea id="stDesc" className="form-control" rows={3} value={description} onChange={(e) => setDescription(e.target.value)} />
              </div>
              <div>
                <label htmlFor="stThumb" className="form-label small">{isEn ? 'Cover Image URL (optional)' : 'Kapak Görseli URL (opsiyonel)'}</label>
                <input id="stThumb" type="url" className="form-control" placeholder="https://... veya /images/mods/..." value={thumbnailUrl} onChange={(e) => setThumbnailUrl(e.target.value)} />
              </div>
              <div className="row g-2">
                <div className="col-6">
                  <label htmlFor="stVer" className="form-label small">{isEn ? 'Version' : 'Sürüm'}</label>
                  <input id="stVer" className="form-control" value={version} onChange={(e) => setVersion(e.target.value)} required />
                </div>
                <div className="col-6">
                  <label htmlFor="stFile" className="form-label small">{isEn ? 'Mod Archive' : 'Mod Arşivi (.zip / .7z)'}</label>
                  <input id="stFile" type="file" className="form-control" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
                </div>
              </div>

              <div className="mf-elevated p-3 d-flex flex-column gap-2">
                <div className="form-check form-switch">
                  <input id="stPaid" type="checkbox" className="form-check-input" checked={isPaid} onChange={(e) => setIsPaid(e.target.checked)} />
                  <label htmlFor="stPaid" className="form-check-label small fw-semibold">
                    {isEn ? 'Paid Mod (Creator earns 85% / Platform 15%)' : 'Ücretli Mod (Üretici %85 / Platform %15)'}
                  </label>
                </div>
                {isPaid && (
                  <div>
                    <label htmlFor="stPrice" className="form-label small mb-1">{isEn ? 'Price (USD/TRY)' : 'Fiyat (₺ / $)'}</label>
                    <input
                      id="stPrice"
                      type="number"
                      step="0.01"
                      min="0.50"
                      className="form-control form-control-sm"
                      value={priceAmount}
                      onChange={(e) => setPriceAmount(e.target.value)}
                      required={isPaid}
                    />
                  </div>
                )}
              </div>

              <div className="form-check">
                <input id="stNsfw" type="checkbox" className="form-check-input" checked={isAdult} onChange={(e) => setIsAdult(e.target.checked)} />
                <label htmlFor="stNsfw" className="form-check-label small">{isEn ? 'Adult content (18+)' : 'Yetişkin içerik (18+)'}</label>
              </div>
              <button type="submit" className="btn mf-btn-accent" disabled={isSubmitting}>
                {isSubmitting
                  ? isEn ? 'Publishing...' : 'Yükleniyor...'
                  : isEn ? 'Publish & Scan File' : 'Yayınla ve Dosyayı Tara'}
              </button>
            </form>
          </div>

          <div className="col-12 col-lg-6 d-flex flex-column gap-3">
            <div className="mf-surface p-4">
              <h2 className="h5 mb-3">{isEn ? `My Mods (${myMods.length})` : `Modlarım (${myMods.length})`}</h2>
              {isLoading ? (
                <LoadingSkeleton rows={3} variant="list" />
              ) : myMods.length === 0 ? (
                <EmptyState
                  title={isEn ? 'No mods yet' : 'Henüz modunuz yok'}
                  hint={isEn ? 'Publish your first mod with the wizard on the left.' : 'Soldaki sihirbaz ile ilk modunuzu yayınlayın.'}
                  icon="bi-cloud-upload"
                />
              ) : (
                <div className="d-flex flex-column gap-2">
                  {myMods.map((mod) => (
                    <div key={mod.id} className="mf-elevated p-3 d-flex flex-wrap justify-content-between align-items-center gap-2">
                      <div>
                        <div className="d-flex align-items-center gap-2">
                          <Link href={`/${locale}/games/${mod.gameSlug}/mods/${mod.slug}`} className="fw-semibold text-decoration-none">
                            {mod.title}
                          </Link>
                          <span className={`badge ${mod.isPaid && (mod.priceCents ?? 0) > 0 ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                            {mod.isPaid && (mod.priceCents ?? 0) > 0 ? formatPrice(mod.priceCents ?? 0, locale) : isEn ? 'Free' : 'Ücretsiz'}
                          </span>
                        </div>
                        <div className="small mf-muted">{mod.gameName} • v{mod.currentVersion} • {mod.uniqueDownloads} tekil</div>
                      </div>
                      <button type="button" className="btn btn-outline-info btn-sm" onClick={() => void handleLoadAnalytics(mod.id)}>
                        {isEn ? 'Analytics' : 'Analitik'}
                      </button>
                    </div>
                  ))}
                </div>
              )}
            </div>

            {analytics && (
              <div className="mf-surface p-4">
                <h3 className="h6 mb-3">{analytics.title} — {isEn ? '30-Day Downloads' : 'Son 30 Gün İndirme Grafiği'}</h3>
                <div className="d-flex gap-3 small mb-3">
                  <span>{isEn ? 'Total' : 'Toplam'}: <strong>{analytics.totalDownloads}</strong></span>
                  <span>{isEn ? 'Unique' : 'Tekil'}: <strong>{analytics.uniqueDownloads}</strong></span>
                  <span>{isEn ? 'Endorsements' : 'Onay'}: <strong>{analytics.endorsementCount}</strong></span>
                </div>
                <div style={{ width: '100%', height: 220 }}>
                  <ResponsiveContainer>
                    <BarChart data={analytics.dailyDownloads}>
                      <CartesianGrid strokeDasharray="3 3" stroke="#273244" />
                      <XAxis dataKey="date" stroke="#94a3b8" fontSize={11} />
                      <YAxis stroke="#94a3b8" fontSize={11} />
                      <Tooltip />
                      <Bar dataKey="totalDownloads" fill="#f08a24" name={isEn ? 'Total' : 'Toplam'} />
                      <Bar dataKey="uniqueDownloads" fill="#14b8a6" name={isEn ? 'Unique' : 'Tekil'} />
                    </BarChart>
                  </ResponsiveContainer>
                </div>
              </div>
            )}
          </div>
        </div>
      )}

      {activeTab === 'wallet' && (
        <div className="d-flex flex-column gap-4">
          <div className="row g-3">
            <div className="col-12 col-sm-6 col-xl-3">
              <div className="mf-kpi-card p-3">
                <div className="small mf-muted">{isEn ? 'Available Balance' : 'Çekilebilir Bakiye'}</div>
                <div className="fs-4 fw-bold text-warning">{formatPrice(availableCents, locale)}</div>
              </div>
            </div>
            <div className="col-12 col-sm-6 col-xl-3">
              <div className="mf-kpi-card p-3">
                <div className="small mf-muted">{isEn ? 'Pending Payouts' : 'Bekleyen Çekimler'}</div>
                <div className="fs-4 fw-bold text-info">{formatPrice(wallet?.pendingPayoutCents ?? 0, locale)}</div>
              </div>
            </div>
            <div className="col-12 col-sm-6 col-xl-3">
              <div className="mf-kpi-card p-3">
                <div className="small mf-muted">{isEn ? 'Total Earned' : 'Toplam Kazanç'}</div>
                <div className="fs-4 fw-bold text-success">{formatPrice(wallet?.totalEarnedCents ?? 0, locale)}</div>
              </div>
            </div>
            <div className="col-12 col-sm-6 col-xl-3">
              <div className="mf-kpi-card p-3">
                <div className="small mf-muted">{isEn ? 'Revenue Split' : 'Gelir Paylaşımı'}</div>
                <div className="fs-4 fw-bold">
                  %85 / %15
                </div>
              </div>
            </div>
          </div>

          <div className="row g-4">
            <div className="col-12 col-lg-7">
              <div className="mf-surface p-4 h-100">
                <div className="d-flex justify-content-between align-items-center mb-3">
                  <h2 className="h5 mb-0">{isEn ? '30-Day Revenue Analytics' : '30 Günlük Gelir Analitiği'}</h2>
                  <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => void loadWallet()}>
                    <i className="bi bi-arrow-clockwise" aria-hidden="true" />
                  </button>
                </div>
                {revenueSeries.length === 0 ? (
                  <p className="small mf-muted mb-0">{isEn ? 'No sales recorded yet.' : 'Henüz satış kaydı bulunmuyor.'}</p>
                ) : (
                  <div style={{ width: '100%', height: 260 }}>
                    <ResponsiveContainer>
                      <AreaChart data={revenueSeries}>
                        <CartesianGrid strokeDasharray="3 3" stroke="#273244" />
                        <XAxis dataKey="date" stroke="#94a3b8" fontSize={11} />
                        <YAxis stroke="#94a3b8" fontSize={11} />
                        <Tooltip />
                        <Area type="monotone" dataKey="creatorShareCents" stroke="#14b8a6" fill="rgba(20,184,166,0.22)" name={isEn ? 'Creator Net (¢)' : 'Üretici Payı (%85)'} />
                        <Area type="monotone" dataKey="grossCents" stroke="#f08a24" fill="rgba(240,138,36,0.18)" name={isEn ? 'Gross Sales (¢)' : 'Brüt Satış'} />
                      </AreaChart>
                    </ResponsiveContainer>
                  </div>
                )}
              </div>
            </div>

            <div className="col-12 col-lg-5">
              <form onSubmit={handleRequestPayout} className="mf-surface p-4 d-flex flex-column gap-3">
                <h2 className="h5 mb-0">{isEn ? 'Request Payout' : 'Ödeme Çekim Talebi'}</h2>
                <div>
                  <label htmlFor="payoutAmount" className="form-label small">{isEn ? 'Amount' : 'Tutar (₺ / $)'}</label>
                  <input
                    id="payoutAmount"
                    type="number"
                    step="0.01"
                    min="1"
                    className="form-control"
                    placeholder="25.00"
                    value={payoutAmount}
                    onChange={(e) => setPayoutAmount(e.target.value)}
                    required
                  />
                </div>
                <div>
                  <label htmlFor="payoutIban" className="form-label small">{isEn ? 'IBAN / Payout Destination' : 'IBAN / Ödeme Hesabı'}</label>
                  <input
                    id="payoutIban"
                    type="text"
                    className="form-control"
                    placeholder="TR00 0000 0000 0000 0000 0000 00"
                    value={payoutIban}
                    onChange={(e) => setPayoutIban(e.target.value)}
                    required
                  />
                </div>
                <button type="submit" className="btn mf-btn-accent" disabled={isRequestingPayout}>
                  {isRequestingPayout
                    ? isEn ? 'Submitting...' : 'Gönderiliyor...'
                    : isEn ? 'Submit Payout Request' : 'Çekim Talebi Gönder'}
                </button>
              </form>
            </div>
          </div>

          {recentPayouts.length > 0 && (
            <div className="mf-surface p-4">
              <h2 className="h6 mb-3">{isEn ? 'Recent Payout Requests' : 'Son Çekim Talepleri'}</h2>
              <div className="table-responsive">
                <table className="table table-sm align-middle mb-0">
                  <thead>
                    <tr>
                      <th>{isEn ? 'Date' : 'Tarih'}</th>
                      <th>{isEn ? 'Destination' : 'Hesap'}</th>
                      <th>{isEn ? 'Amount' : 'Tutar'}</th>
                      <th>{isEn ? 'Status' : 'Durum'}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {recentPayouts.map((p) => {
                      const statusMeta = getPayoutStatusMeta(p.payoutStatus, isEn);
                      return (
                        <tr key={p.id}>
                          <td className="small">{new Date(p.createdAtUtc).toLocaleDateString(isEn ? 'en-US' : 'tr-TR')}</td>
                          <td className="small font-monospace">{p.payoutDestination ?? '-'}</td>
                          <td className="small fw-semibold">{formatPrice(Math.abs(p.amountCents), locale)}</td>
                          <td><span className={`badge ${statusMeta.cls}`}>{statusMeta.label}</span></td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      )}

      {activeTab === 'modpack' && (
        <form onSubmit={handleCreateModPack} className="mf-surface p-4 d-flex flex-column gap-3">
          <h2 className="h5 mb-0">{isEn ? 'Create Discounted ModPack Bundle' : 'İndirimli ModPaketi Oluştur'}</h2>
          <p className="small mf-muted mb-0">
            {isEn ? 'Select at least 2 of your mods to offer together at a bundle discount.' : 'En az 2 modunuzu seçerek indirimli tek bir paket halinde satışa sunun.'}
          </p>
          <div className="row g-3">
            <div className="col-12 col-md-8">
              <label htmlFor="packTitle" className="form-label small">{isEn ? 'Bundle Title' : 'Paket Başlığı'}</label>
              <input id="packTitle" className="form-control" value={packTitle} onChange={(e) => setPackTitle(e.target.value)} required />
            </div>
            <div className="col-12 col-md-4">
              <label htmlFor="packDiscount" className="form-label small">{isEn ? 'Discount (%)' : 'İndirim Oranı (%)'}</label>
              <input
                id="packDiscount"
                type="number"
                min={5}
                max={70}
                className="form-control"
                value={packDiscount}
                onChange={(e) => setPackDiscount(e.target.value)}
                required
              />
            </div>
            <div className="col-12">
              <label htmlFor="packDesc" className="form-label small">{isEn ? 'Description' : 'Açıklama'}</label>
              <textarea id="packDesc" className="form-control" rows={2} value={packDesc} onChange={(e) => setPackDesc(e.target.value)} required />
            </div>
          </div>

          <div>
            <div className="small fw-semibold mb-2">
              {isEn ? `Select Mods (${packModIds.length} selected)` : `Modları Seçin (${packModIds.length} seçili)`}
            </div>
            {myMods.length === 0 ? (
              <p className="small mf-muted">{isEn ? 'Publish mods first to build bundles.' : 'Paket oluşturmak için önce mod yayınlayın.'}</p>
            ) : (
              <div className="row g-2">
                {myMods.map((mod) => {
                  const checked = packModIds.includes(mod.id);
                  return (
                    <div key={mod.id} className="col-12 col-md-6">
                      <label className={`mf-elevated p-2 d-flex align-items-center gap-2 w-100 ${checked ? 'border-warning' : ''}`}>
                        <input
                          type="checkbox"
                          className="form-check-input mt-0"
                          checked={checked}
                          onChange={() => togglePackMod(mod.id)}
                        />
                        <span className="flex-grow-1 small fw-semibold text-truncate">{mod.title}</span>
                        <span className="badge mf-badge-paid">
                          {formatPrice(mod.priceCents ?? 0, locale)}
                        </span>
                      </label>
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          <button type="submit" className="btn mf-btn-accent align-self-start" disabled={isCreatingPack || packModIds.length < 2}>
            {isCreatingPack
              ? isEn ? 'Creating...' : 'Oluşturuluyor...'
              : isEn ? 'Publish ModPack' : 'ModPaketini Yayınla'}
          </button>
        </form>
      )}
    </div>
  );
}
