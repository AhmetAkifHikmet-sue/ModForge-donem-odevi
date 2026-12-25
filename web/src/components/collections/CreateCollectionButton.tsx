'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type {
  CreateCollectionRequest,
  GameDetail,
  GameSummary,
  ModCollection,
  ModDetail,
  ModFile,
  PagedResponse,
  SearchModHit,
} from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { reorderArray } from '@/lib/playerHelpers';

interface SelectedCollectionItem {
  modId: string;
  title: string;
  gameSlug: string;
  files: ModFile[];
  modFileId: string;
  isRequired: boolean;
  loadOrder: number;
  installNotes: string;
}

interface CreateCollectionButtonProps {
  locale: Locale;
}

export function CreateCollectionButton({ locale }: CreateCollectionButtonProps) {
  const router = useRouter();
  const { user, showToast } = useAppAuth();
  const isEn = locale === 'en';

  const [isOpen, setIsOpen] = useState(false);
  const [games, setGames] = useState<GameSummary[]>([]);
  const [selectedGameSlug, setSelectedGameSlug] = useState('');
  const [gameVersions, setGameVersions] = useState<string[]>([]);
  const [gameVersion, setGameVersion] = useState('');
  const [title, setTitle] = useState('');
  const [summary, setSummary] = useState('');
  const [isAdultContent, setIsAdultContent] = useState(false);

  const [modQuery, setModQuery] = useState('');
  const [modResults, setModResults] = useState<SearchModHit[]>([]);
  const [isSearchingMods, setIsSearchingMods] = useState(false);
  const [loadingModId, setLoadingModId] = useState<string | null>(null);
  const [selectedItems, setSelectedItems] = useState<SelectedCollectionItem[]>([]);
  const [draggedIndex, setDraggedIndex] = useState<number | null>(null);
  const [dragOverIndex, setDragOverIndex] = useState<number | null>(null);

  const [isSubmitting, setIsSubmitting] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const closeModal = useCallback(() => {
    setIsOpen(false);
    setErrorMessage(null);
  }, []);

  useEffect(() => {
    if (!isOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') closeModal();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isOpen, closeModal]);

  useEffect(() => {
    if (!isOpen || games.length > 0) return;
    const controller = new AbortController();
    void apiFetch<PagedResponse<GameSummary>>(`${API_ROUTES.games}?pageSize=50`, {
      locale,
      skipAuth: true,
      signal: controller.signal,
    })
      .then((res) => {
        const list = Array.isArray(res.items) ? res.items : [];
        setGames(list);
        if (list[0]) {
          setSelectedGameSlug((prev) => prev || list[0].slug);
        }
      })
      .catch(() => {
        // Handled cleanly if game list stays empty.
      });
    return () => controller.abort();
  }, [isOpen, games.length, locale]);

  useEffect(() => {
    if (!isOpen || !selectedGameSlug) return;
    const controller = new AbortController();
    void apiFetch<GameDetail>(`${API_ROUTES.games}/${encodeURIComponent(selectedGameSlug)}`, {
      locale,
      skipAuth: true,
      signal: controller.signal,
    })
      .then((detail) => {
        const versions = (detail.versions ?? []).map((v) => v.versionLabel);
        setGameVersions(versions);
        const latest = detail.versions?.find((v) => v.isLatest)?.versionLabel ?? versions[0] ?? '';
        setGameVersion(latest);
      })
      .catch(() => {
        setGameVersions([]);
      });
    return () => controller.abort();
  }, [isOpen, selectedGameSlug, locale]);

  useEffect(() => {
    if (!isOpen || !selectedGameSlug) return;
    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      setIsSearchingMods(true);
      try {
        const qs = new URLSearchParams({
          gameSlug: selectedGameSlug,
          pageSize: '8',
          sortBy: 'popular',
          includeAdult: isAdultContent ? 'true' : 'false',
        });
        if (modQuery.trim()) qs.set('q', modQuery.trim());
        const res = await apiFetch<PagedResponse<SearchModHit>>(
          `${API_ROUTES.searchMods}?${qs.toString()}`,
          { locale, skipAuth: true, signal: controller.signal }
        );
        setModResults(Array.isArray(res.items) ? res.items : []);
      } catch (err) {
        if (err instanceof Error && err.name === 'AbortError') return;
        setModResults([]);
      } finally {
        setIsSearchingMods(false);
      }
    }, 220);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [isOpen, selectedGameSlug, modQuery, isAdultContent, locale]);

  const handleOpen = () => {
    if (!user) {
      showToast(
        isEn ? 'Please sign in to create a collection.' : 'Koleksiyon oluşturmak için giriş yapın.',
        'warning'
      );
      return;
    }
    setErrorMessage(null);
    setIsOpen(true);
  };

  const handleAddMod = async (hit: SearchModHit) => {
    if (selectedItems.some((item) => item.modId === hit.id)) return;
    setLoadingModId(hit.id);
    setErrorMessage(null);
    try {
      const detail = await apiFetch<ModDetail>(`${API_ROUTES.mods}/${hit.id}`, {
        locale,
        skipAuth: true,
      });
      if (!detail.files || detail.files.length === 0) {
        setErrorMessage(
          isEn
            ? `"${hit.title}" has no uploaded files yet.`
            : `"${hit.title}" modunda henüz yüklenmiş dosya yok.`
        );
        return;
      }
      const primary = detail.files.find((f) => f.isPrimary) ?? detail.files[0];
      setSelectedItems((prev) => [
        ...prev,
        {
          modId: detail.id,
          title: detail.title,
          gameSlug: detail.gameSlug,
          files: detail.files,
          modFileId: primary.id,
          isRequired: true,
          loadOrder: prev.length + 1,
          installNotes: '',
        },
      ]);
    } catch (error) {
      setErrorMessage(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Could not load mod files.'
            : 'Mod dosyaları getirilemedi.'
      );
    } finally {
      setLoadingModId(null);
    }
  };

  const updateItem = (modId: string, patch: Partial<SelectedCollectionItem>) => {
    setSelectedItems((prev) =>
      prev.map((item) => (item.modId === modId ? { ...item, ...patch } : item))
    );
  };

  const removeItem = (modId: string) => {
    setSelectedItems((prev) =>
      prev
        .filter((item) => item.modId !== modId)
        .map((item, idx) => ({ ...item, loadOrder: idx + 1 }))
    );
  };

  const moveItem = (index: number, delta: -1 | 1) => {
    setSelectedItems((prev) => {
      const target = index + delta;
      if (target < 0 || target >= prev.length) return prev;
      return reorderArray(prev, index, target).map((item, idx) => ({ ...item, loadOrder: idx + 1 }));
    });
  };

  const handleDragStart = (event: React.DragEvent<HTMLDivElement>, index: number) => {
    setDraggedIndex(index);
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData('text/plain', String(index));
  };

  const handleDragOver = (event: React.DragEvent<HTMLDivElement>, index: number) => {
    event.preventDefault();
    event.dataTransfer.dropEffect = 'move';
    if (dragOverIndex !== index) {
      setDragOverIndex(index);
    }
  };

  const handleDrop = (event: React.DragEvent<HTMLDivElement>, targetIndex: number) => {
    event.preventDefault();
    if (draggedIndex !== null) {
      setSelectedItems((prev) =>
        reorderArray(prev, draggedIndex, targetIndex).map((item, idx) => ({
          ...item,
          loadOrder: idx + 1,
        }))
      );
    }
    setDraggedIndex(null);
    setDragOverIndex(null);
  };

  const handleDragEnd = () => {
    setDraggedIndex(null);
    setDragOverIndex(null);
  };

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setErrorMessage(null);

    if (!selectedGameSlug || !title.trim() || !summary.trim() || !gameVersion.trim()) {
      setErrorMessage(
        isEn ? 'Please fill all required collection fields.' : 'Lütfen zorunlu koleksiyon alanlarını doldurun.'
      );
      return;
    }

    if (selectedItems.length === 0) {
      setErrorMessage(
        isEn ? 'Add at least one mod to the collection.' : 'Koleksiyona en az bir mod ekleyin.'
      );
      return;
    }

    setIsSubmitting(true);
    try {
      const payload: CreateCollectionRequest = {
        gameSlug: selectedGameSlug,
        title: title.trim(),
        summary: summary.trim(),
        gameVersion: gameVersion.trim(),
        isAdultContent,
        items: selectedItems.map((item) => ({
          modId: item.modId,
          modFileId: item.modFileId,
          isRequired: item.isRequired,
          loadOrder: item.loadOrder,
          installNotes: item.installNotes.trim() || null,
        })),
      };

      const created = await apiFetch<ModCollection>(API_ROUTES.collections, {
        method: 'POST',
        locale,
        body: JSON.stringify(payload),
      });

      showToast(
        isEn ? 'Collection created!' : 'Koleksiyon oluşturuldu!',
        'success'
      );
      setIsOpen(false);
      setTitle('');
      setSummary('');
      setSelectedItems([]);
      router.push(`/${locale}/collections/${created.slug}`);
      router.refresh();
    } catch (error) {
      setErrorMessage(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Failed to create collection.'
            : 'Koleksiyon oluşturulamadı.'
      );
    } finally {
      setIsSubmitting(false);
    }
  };

  if (!user) {
    return (
      <Link href={`/${locale}/auth/login`} className="btn mf-btn-accent btn-sm">
        <i className="bi bi-plus-circle me-1" aria-hidden="true" />
        {isEn ? 'Sign in to Create' : 'Oluşturmak için Giriş Yap'}
      </Link>
    );
  }

  return (
    <>
      <button type="button" className="btn mf-btn-accent btn-sm" onClick={handleOpen}>
        <i className="bi bi-plus-circle me-1" aria-hidden="true" />
        {isEn ? 'New Collection' : 'Yeni Koleksiyon'}
      </button>

      {isOpen && (
        <>
          <div className="mf-overlay-backdrop" onClick={closeModal} aria-hidden="true" />
          <div
            className="mf-modal-panel p-4"
            style={{ width: 'min(780px, calc(100vw - 1.5rem))' }}
            role="dialog"
            aria-modal="true"
            aria-label={isEn ? 'Create Collection' : 'Yeni Koleksiyon Oluştur'}
          >
            <div className="d-flex justify-content-between align-items-center mb-3">
              <h2 className="h5 mb-0 d-flex align-items-center gap-2">
                <i className="bi bi-collection text-warning" aria-hidden="true" />
                <span>{isEn ? 'Create Version-Pinned Collection' : 'Sürümü Sabit Koleksiyon Oluştur'}</span>
              </h2>
              <button
                type="button"
                className="btn-close"
                aria-label={isEn ? 'Close modal' : 'Kapat'}
                onClick={closeModal}
              />
            </div>

            {errorMessage && (
              <div className="alert alert-danger py-2 small mb-3" role="alert">
                {errorMessage}
              </div>
            )}

            <form onSubmit={handleSubmit} className="d-flex flex-column gap-3">
              <div className="row g-2">
                <div className="col-12 col-md-6">
                  <label htmlFor="colGame" className="form-label small mf-muted mb-1">
                    {isEn ? 'Game' : 'Oyun'}
                  </label>
                  <select
                    id="colGame"
                    className="form-select form-select-sm"
                    value={selectedGameSlug}
                    onChange={(e) => {
                      setSelectedGameSlug(e.target.value);
                      setSelectedItems([]);
                    }}
                    required
                  >
                    {games.map((g) => (
                      <option key={g.id} value={g.slug}>
                        {g.name}
                      </option>
                    ))}
                  </select>
                </div>
                <div className="col-12 col-md-6">
                  <label htmlFor="colVersion" className="form-label small mf-muted mb-1">
                    {isEn ? 'Target Game Version' : 'Hedef Oyun Sürümü'}
                  </label>
                  <input
                    id="colVersion"
                    list="colVersionList"
                    type="text"
                    className="form-control form-control-sm"
                    value={gameVersion}
                    onChange={(e) => setGameVersion(e.target.value)}
                    placeholder="1.6.1170"
                    required
                  />
                  <datalist id="colVersionList">
                    {gameVersions.map((ver) => (
                      <option key={ver} value={ver} />
                    ))}
                  </datalist>
                </div>
              </div>

              <div>
                <label htmlFor="colTitle" className="form-label small mf-muted mb-1">
                  {isEn ? 'Collection Title' : 'Koleksiyon Başlığı'}
                </label>
                <input
                  id="colTitle"
                  type="text"
                  className="form-control form-control-sm"
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                  placeholder={isEn ? 'e.g. Vanilla+ Essential Pack' : 'örn. Temel Kalite ve Grafik Paketi'}
                  required
                />
              </div>

              <div>
                <label htmlFor="colSummary" className="form-label small mf-muted mb-1">
                  {isEn ? 'Summary' : 'Özet Açıklama'}
                </label>
                <textarea
                  id="colSummary"
                  rows={2}
                  className="form-control form-control-sm"
                  value={summary}
                  onChange={(e) => setSummary(e.target.value)}
                  required
                />
              </div>

              <div className="form-check">
                <input
                  id="colAdult"
                  type="checkbox"
                  className="form-check-input"
                  checked={isAdultContent}
                  onChange={(e) => setIsAdultContent(e.target.checked)}
                />
                <label htmlFor="colAdult" className="form-check-label small">
                  {isEn ? 'Contains 18+ adult content' : '18+ yetişkin içerik barındırır'}
                </label>
              </div>

              <div className="mf-elevated p-3 d-flex flex-column gap-2">
                <div className="d-flex justify-content-between align-items-center">
                  <span className="small fw-semibold">
                    {isEn ? 'Pick Mods for Load Order' : 'Yükleme Sırasına Mod Ekle'}
                  </span>
                  {isSearchingMods && <span className="spinner-border spinner-border-sm" aria-hidden="true" />}
                </div>
                <label htmlFor="colModSearch" className="visually-hidden">
                  {isEn ? 'Search mods to add' : 'Eklenecek mod ara'}
                </label>
                <input
                  id="colModSearch"
                  type="search"
                  className="form-control form-control-sm"
                  placeholder={isEn ? 'Search mods for this game...' : 'Bu oyun için mod ara...'}
                  value={modQuery}
                  onChange={(e) => setModQuery(e.target.value)}
                />
                <div className="d-flex flex-column gap-1" style={{ maxHeight: 170, overflowY: 'auto' }}>
                  {modResults.length === 0 && !isSearchingMods ? (
                    <div className="small mf-muted py-2 text-center">
                      {isEn ? 'No mods found for this filter.' : 'Bu filtre için mod bulunamadı.'}
                    </div>
                  ) : (
                    modResults.map((hit) => {
                      const alreadyAdded = selectedItems.some((item) => item.modId === hit.id);
                      return (
                        <div
                          key={hit.id}
                          className="d-flex justify-content-between align-items-center gap-2 p-2 rounded"
                          style={{ backgroundColor: 'var(--mf-bg-canvas)' }}
                        >
                          <div className="min-w-0">
                            <div className="small fw-semibold text-truncate">{hit.title}</div>
                            <div className="small mf-muted text-truncate">{hit.authorName}</div>
                          </div>
                          <button
                            type="button"
                            className={`btn btn-sm flex-shrink-0 ${alreadyAdded ? 'btn-success' : 'btn-outline-warning'}`}
                            disabled={alreadyAdded || loadingModId === hit.id}
                            onClick={() => void handleAddMod(hit)}
                          >
                            {loadingModId === hit.id ? (
                              <span className="spinner-border spinner-border-sm" aria-hidden="true" />
                            ) : alreadyAdded ? (
                              isEn ? 'Added' : 'Eklendi'
                            ) : (
                              `+ ${isEn ? 'Add' : 'Ekle'}`
                            )}
                          </button>
                        </div>
                      );
                    })
                  )}
                </div>
              </div>

              <div className="d-flex flex-column gap-2">
                <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                  <div className="small fw-semibold">
                    {isEn ? 'Selected Mods' : 'Seçili Modlar'} ({selectedItems.length})
                  </div>
                  {selectedItems.length > 1 && (
                    <span className="small mf-muted">
                      <i className="bi bi-grip-vertical me-1" aria-hidden="true" />
                      {isEn
                        ? 'Drag & drop or use ↑/↓ to reorder'
                        : 'Sürükle-bırak veya ↑/↓ ile sıralayın'}
                    </span>
                  )}
                </div>
                {selectedItems.length === 0 ? (
                  <p className="small mf-muted mb-0">
                    {isEn ? 'No mods added yet.' : 'Henüz mod eklenmedi.'}
                  </p>
                ) : (
                  selectedItems.map((item, idx) => {
                    const isDragging = draggedIndex === idx;
                    const isDragOver = dragOverIndex === idx && draggedIndex !== idx;
                    return (
                      <div
                        key={item.modId}
                        draggable={!isSubmitting}
                        onDragStart={(e) => handleDragStart(e, idx)}
                        onDragOver={(e) => handleDragOver(e, idx)}
                        onDragLeave={() => {
                          if (dragOverIndex === idx) setDragOverIndex(null);
                        }}
                        onDrop={(e) => handleDrop(e, idx)}
                        onDragEnd={handleDragEnd}
                        aria-grabbed={isDragging}
                        className={`mf-elevated mf-dnd-item p-2 d-flex flex-column gap-2 ${
                          isDragging ? 'mf-dnd-dragging' : ''
                        } ${isDragOver ? 'mf-dnd-over' : ''}`}
                      >
                        <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                          <div className="d-flex align-items-center gap-2 min-w-0">
                            <i className="bi bi-grip-vertical mf-muted flex-shrink-0" aria-hidden="true" />
                            <span className="badge text-bg-secondary">#{item.loadOrder}</span>
                            <strong className="small text-truncate">{item.title}</strong>
                          </div>
                        <div className="d-flex align-items-center gap-1">
                          <button
                            type="button"
                            className="btn btn-outline-secondary btn-sm py-0 px-1"
                            disabled={idx === 0}
                            aria-label={isEn ? 'Move up' : 'Yukarı taşı'}
                            onClick={() => moveItem(idx, -1)}
                          >
                            <i className="bi bi-arrow-up" aria-hidden="true" />
                          </button>
                          <button
                            type="button"
                            className="btn btn-outline-secondary btn-sm py-0 px-1"
                            disabled={idx === selectedItems.length - 1}
                            aria-label={isEn ? 'Move down' : 'Aşağı taşı'}
                            onClick={() => moveItem(idx, 1)}
                          >
                            <i className="bi bi-arrow-down" aria-hidden="true" />
                          </button>
                          <button
                            type="button"
                            className="btn btn-outline-danger btn-sm py-0 px-1"
                            aria-label={isEn ? 'Remove mod' : 'Modu kaldır'}
                            onClick={() => removeItem(item.modId)}
                          >
                            <i className="bi bi-trash3" aria-hidden="true" />
                          </button>
                        </div>
                      </div>
                      <div className="row g-2 align-items-center">
                        <div className="col-12 col-md-5">
                          <label htmlFor={`file-${item.modId}`} className="visually-hidden">
                            {isEn ? 'Pinned file version' : 'Sabit dosya sürümü'}
                          </label>
                          <select
                            id={`file-${item.modId}`}
                            className="form-select form-select-sm"
                            value={item.modFileId}
                            onChange={(e) => updateItem(item.modId, { modFileId: e.target.value })}
                          >
                            {item.files.map((f) => (
                              <option key={f.id} value={f.id}>
                                v{f.version} — {f.displayName}
                              </option>
                            ))}
                          </select>
                        </div>
                        <div className="col-5 col-md-3">
                          <div className="form-check">
                            <input
                              id={`req-${item.modId}`}
                              type="checkbox"
                              className="form-check-input"
                              checked={item.isRequired}
                              onChange={(e) => updateItem(item.modId, { isRequired: e.target.checked })}
                            />
                            <label htmlFor={`req-${item.modId}`} className="form-check-label small">
                              {isEn ? 'Required' : 'Zorunlu'}
                            </label>
                          </div>
                        </div>
                        <div className="col-7 col-md-4">
                          <label htmlFor={`notes-${item.modId}`} className="visually-hidden">
                            {isEn ? 'Install notes' : 'Kurulum notu'}
                          </label>
                          <input
                            id={`notes-${item.modId}`}
                            type="text"
                            className="form-control form-control-sm"
                            placeholder={isEn ? 'Install note (optional)' : 'Kurulum notu (opsiyonel)'}
                            value={item.installNotes}
                            onChange={(e) => updateItem(item.modId, { installNotes: e.target.value })}
                          />
                        </div>
                        </div>
                      </div>
                    );
                  })
                )}
              </div>

              <div className="d-flex justify-content-end gap-2 pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
                <button type="button" className="btn btn-outline-secondary btn-sm" onClick={closeModal}>
                  {isEn ? 'Cancel' : 'İptal'}
                </button>
                <button
                  type="submit"
                  className="btn mf-btn-accent btn-sm"
                  disabled={isSubmitting || selectedItems.length === 0}
                >
                  {isSubmitting ? (
                    <>
                      <span className="spinner-border spinner-border-sm me-1" aria-hidden="true" />
                      {isEn ? 'Creating...' : 'Oluşturuluyor...'}
                    </>
                  ) : (
                    isEn ? 'Publish Collection' : 'Koleksiyonu Yayınla'
                  )}
                </button>
              </div>
            </form>
          </div>
        </>
      )}
    </>
  );
}
